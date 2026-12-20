using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Starlights.Cli;

internal static class RepositorySnapshot
{
    private const string _algorithm = "starlights-cli-repository-snapshot-sha256-v1";
    private static readonly UTF8Encoding _strictUtf8 = new(false, true);
    private static readonly JsonSerializerOptions _compact = new() { WriteIndented = false };
    private static readonly JsonSerializerOptions _indented = new() { WriteIndented = true };

    internal static async Task<int> CaptureCommandAsync(string repository)
    {
        try
        {
            var rootBytes = (await Git(Path.GetFullPath(repository), ["rev-parse", "--show-toplevel"])).Output;
            if (rootBytes.Length == 0 || rootBytes[^1] != (byte)'\n')
            {
                throw new InvalidDataException("Malformed Git repository root.");
            }
            var root = Decode(rootBytes[..^1]);
            var first = await Capture(root);
            var second = await Capture(root);
            var canonical = first.ToJsonString(_compact);
            if (canonical != second.ToJsonString(_compact))
            {
                throw new InvalidOperationException("Repository changed during capture; pause writers and retry.");
            }
            var snapshot = new JsonObject
            {
                ["algorithm"] = _algorithm,
                ["fingerprint"] = Hash(Encoding.UTF8.GetBytes(canonical)),
                ["manifest"] = first
            };
            Console.WriteLine(snapshot.ToJsonString(_indented));
            return 0;
        }
        catch (Exception exception) when (IsOperationalError(exception))
        {
            Console.Error.WriteLine($"snapshot error: {exception.Message}");
            return 2;
        }
    }

    internal static async Task<int> CompareCommandAsync(string before, string after)
    {
        try
        {
            var left = await ReadSnapshot(before);
            var right = await ReadSnapshot(after);
            var leftAlgorithm = left["algorithm"]?.GetValue<string>() ?? "legacy-unversioned";
            var rightAlgorithm = right["algorithm"]?.GetValue<string>() ?? "legacy-unversioned";
            if (leftAlgorithm != _algorithm || rightAlgorithm != _algorithm)
            {
                throw new InvalidDataException($"Incompatible snapshot algorithms: {leftAlgorithm} vs {rightAlgorithm}; recapture both with {_algorithm}. No content conclusion.");
            }
            var leftFingerprint = left["fingerprint"]!.GetValue<string>();
            var rightFingerprint = right["fingerprint"]!.GetValue<string>();
            var changes = new JsonArray();
            if (leftFingerprint != rightFingerprint)
            {
                var a = left["manifest"]!.AsObject();
                var b = right["manifest"]!.AsObject();
                foreach (var key in new[] { "head", "objectFormat", "platform" })
                {
                    if (!JsonNode.DeepEquals(a[key], b[key]))
                    {
                        changes.Add(new JsonObject { ["field"] = key, ["before"] = a[key]!.DeepClone(), ["after"] = b[key]!.DeepClone() });
                    }
                }
                var first = a["paths"]!.AsArray().ToDictionary(p => p!["path"]!.GetValue<string>());
                var second = b["paths"]!.AsArray().ToDictionary(p => p!["path"]!.GetValue<string>());
                foreach (var path in first.Keys.Union(second.Keys).Order(BytePathComparer.Instance))
                {
                    first.TryGetValue(path, out var oldEntry);
                    second.TryGetValue(path, out var newEntry);
                    if (!JsonNode.DeepEquals(oldEntry, newEntry))
                    {
                        var fields = new JsonArray();
                        if (oldEntry is null)
                        {
                            fields.Add("added");
                        }
                        else if (newEntry is null)
                        {
                            fields.Add("removed");
                        }
                        else
                        {
                            foreach (var field in new[] { "index", "status", "working" })
                            {
                                if (!JsonNode.DeepEquals(oldEntry[field], newEntry[field]))
                                {
                                    fields.Add(field);
                                }
                            }
                        }
                        changes.Add(new JsonObject
                        {
                            ["path"] = Decode(Convert.FromBase64String(path)),
                            ["pathBase64"] = path,
                            ["fields"] = fields
                        });
                    }
                }
            }
            Console.WriteLine(new JsonObject
            {
                ["status"] = leftFingerprint == rightFingerprint ? "match" : "changed",
                ["algorithm"] = _algorithm,
                ["before"] = leftFingerprint,
                ["after"] = rightFingerprint,
                ["changes"] = changes
            }.ToJsonString(_compact));
            return leftFingerprint == rightFingerprint ? 0 : 1;
        }
        catch (Exception exception) when (IsOperationalError(exception))
        {
            Console.Error.WriteLine($"snapshot error: {exception.Message}");
            return 2;
        }
    }

    private static async Task<JsonObject> Capture(string root)
    {
        var headResult = await Git(root, ["rev-parse", "--verify", "--quiet", "HEAD"], allowOne: true);
        var head = headResult.ExitCode == 0
            ? Decode(headResult.Output).Trim()
            : $"unborn:{Decode((await Git(root, ["symbolic-ref", "HEAD"])).Output).Trim()}";
        var format = Decode((await Git(root, ["rev-parse", "--show-object-format"])).Output).Trim();
        var entries = new Dictionary<string, JsonObject>();
        JsonObject Entry(byte[] raw)
        {
            ValidatePath(raw);
            var key = Convert.ToBase64String(raw);
            if (!entries.TryGetValue(key, out var item))
            {
                item = new JsonObject { ["path"] = key, ["index"] = new JsonArray(), ["status"] = new JsonArray() };
                entries.Add(key, item);
            }
            return item;
        }
        var index = SplitZero((await Git(root, ["ls-files", "--stage", "-z", "--full-name"])).Output);
        foreach (var record in index)
        {
            var tab = Array.IndexOf(record, (byte)'\t');
            if (tab < 0)
            {
                throw new InvalidDataException("Malformed Git index record.");
            }
            var metadata = Encoding.ASCII.GetString(record, 0, tab);
            var match = Regex.Match(metadata, @"^([0-7]{6}) ([0-9a-f]+) ([0-3])$");
            if (!match.Success || match.Groups[1].Value is not ("100644" or "100755" or "120000"))
            {
                throw new InvalidDataException($"Unsupported or malformed Git index metadata: {metadata}");
            }
            Entry(record[(tab + 1)..])["index"]!.AsArray().Add(new JsonObject
            {
                ["mode"] = match.Groups[1].Value,
                ["oid"] = match.Groups[2].Value,
                ["stage"] = int.Parse(match.Groups[3].Value, System.Globalization.CultureInfo.InvariantCulture)
            });
        }
        var statuses = SplitZero((await Git(root, ["status", "--porcelain=v1", "-z", "--untracked-files=all", "--ignore-submodules=none", "--renames"])).Output);
        for (var i = 0; i < statuses.Count; i++)
        {
            var record = statuses[i];
            if (record.Length < 4 || record[2] != (byte)' ')
            {
                throw new InvalidDataException("Malformed Git status record.");
            }
            var code = Encoding.ASCII.GetString(record, 0, 2);
            var target = record[3..];
            byte[]? source = null;
            if (code.Contains('R') || code.Contains('C'))
            {
                if (++i >= statuses.Count)
                {
                    throw new InvalidDataException("Missing Git rename source.");
                }
                source = statuses[i];
            }
            var status = new JsonObject
            {
                ["code"] = code,
                ["target"] = Convert.ToBase64String(target),
                ["source"] = source is null ? null : Convert.ToBase64String(source)
            };
            Entry(target)["status"]!.AsArray().Add(status);
            if (source is not null)
            {
                Entry(source)["status"]!.AsArray().Add(status.DeepClone());
            }
        }
        var paths = new JsonArray();
        foreach (var key in entries.Keys.Order(BytePathComparer.Instance))
        {
            var item = entries[key];
            item["working"] = await Working(root, Decode(Convert.FromBase64String(key)));
            paths.Add(item);
        }
        return new JsonObject
        {
            ["head"] = head,
            ["objectFormat"] = format,
            ["platform"] = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "unix",
            ["paths"] = paths
        };
    }

    private static async Task<JsonObject> Working(string root, string path)
    {
        var parts = path.Split('/');
        var current = root;
        for (var i = 0; i < parts.Length; i++)
        {
            current = Path.Combine(current, parts[i]);
            FileAttributes attributes;
            try
            {
                attributes = File.GetAttributes(current);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                return new JsonObject { ["type"] = "missing" };
            }
            if (i < parts.Length - 1)
            {
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new InvalidDataException($"Symlink parent unsupported: {path}");
                }
                if ((attributes & FileAttributes.Directory) == 0)
                {
                    return new JsonObject { ["type"] = "missing" };
                }
                continue;
            }
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                byte[] target;
                int linkMode;
                if (OperatingSystem.IsWindows())
                {
                    var link = new FileInfo(current).LinkTarget ?? throw new InvalidDataException($"Unsupported reparse point: {path}");
                    target = Encoding.UTF8.GetBytes(link);
                    linkMode = (int)(attributes & FileAttributes.ReadOnly);
                }
                else
                {
                    var result = await Run("readlink", [current], root);
                    if (result.ExitCode != 0 || result.Output.Length == 0 || result.Output[^1] != (byte)'\n')
                    {
                        throw new InvalidDataException($"Cannot read symbolic link: {path}");
                    }
                    target = result.Output[..^1];
                    var stat = await Run("stat", OperatingSystem.IsMacOS() ? ["-f", "%Lp", current] : ["-c", "%a", current], root);
                    if (stat.ExitCode != 0)
                    {
                        throw new InvalidDataException($"Cannot read symbolic link mode: {path}");
                    }
                    linkMode = Convert.ToInt32(Encoding.ASCII.GetString(stat.Output).Trim(), 8);
                }
                return new JsonObject { ["type"] = "symlink", ["mode"] = linkMode, ["sha256"] = Hash(target) };
            }
            if ((attributes & FileAttributes.Directory) != 0)
            {
                throw new InvalidDataException($"Unsupported working tree file type: {path}");
            }
            if (!OperatingSystem.IsWindows())
            {
                var regular = await Run("/bin/sh", ["-c", "test -f \"$1\"", "snapshot", current], root);
                if (regular.ExitCode != 0)
                {
                    throw new InvalidDataException($"Unsupported working tree file type: {path}");
                }
            }
            var mode = OperatingSystem.IsWindows()
                ? (int)(attributes & FileAttributes.ReadOnly)
                : (int)File.GetUnixFileMode(current);
            using var stream = File.OpenRead(current);
            return new JsonObject { ["type"] = "file", ["mode"] = mode, ["sha256"] = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream)) };
        }
        throw new InvalidDataException($"Empty path: {path}");
    }

    private static void ValidatePath(byte[] raw)
    {
        var path = Decode(raw);
        if (path.Split('/').Any(part => part.Length == 0 || part is "." or ".."
            || (OperatingSystem.IsWindows() && (part.Contains('\\') || part.Contains(':')))))
        {
            throw new InvalidDataException($"Unsafe Git path: base64:{Convert.ToBase64String(raw)}");
        }
    }

    private static string Decode(byte[] raw)
    {
        try
        {
            return _strictUtf8.GetString(raw);
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidDataException($"Non-UTF-8 path unsupported: base64:{Convert.ToBase64String(raw)}; use tools/repository-snapshot.mjs.");
        }
    }

    private static List<byte[]> SplitZero(byte[] bytes)
    {
        var result = new List<byte[]>();
        var start = 0;
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == 0)
            {
                result.Add(bytes[start..i]);
                start = i + 1;
            }
        }
        if (start != bytes.Length)
        {
            throw new InvalidDataException("Git output is not NUL terminated.");
        }
        return result;
    }

    private static async Task<JsonObject> ReadSnapshot(string path)
    {
        var text = (await File.ReadAllTextAsync(path)).TrimStart('\uFEFF');
        JsonObject snapshot;
        try
        {
            snapshot = JsonNode.Parse(text)?.AsObject() ?? throw new JsonException();
        }
        catch (JsonException)
        {
            if (Regex.IsMatch(text, @"^\s*[0-9a-fA-F]{64}\s*$"))
            {
                return new JsonObject { ["algorithm"] = "legacy-unversioned" };
            }
            throw new InvalidDataException($"Invalid snapshot JSON: {path}");
        }
        if (snapshot["algorithm"]?.GetValue<string>() != _algorithm)
        {
            return snapshot;
        }
        var manifest = snapshot["manifest"] as JsonObject;
        var fingerprint = snapshot["fingerprint"]?.GetValue<string>();
        if (manifest is null || fingerprint is null || !Regex.IsMatch(fingerprint, "^[0-9a-f]{64}$")
            || !ValidManifest(manifest)
            || Hash(Encoding.UTF8.GetBytes(manifest.ToJsonString(_compact))) != fingerprint)
        {
            throw new InvalidDataException($"Invalid or corrupted snapshot: {path}");
        }
        return snapshot;
    }

    private static bool ValidManifest(JsonObject manifest)
    {
        try
        {
            _ = manifest["head"]!.GetValue<string>();
            _ = manifest["objectFormat"]!.GetValue<string>();
            _ = manifest["platform"]!.GetValue<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var node in manifest["paths"]!.AsArray())
            {
                var entry = node!.AsObject();
                var path = entry["path"]!.GetValue<string>();
                if (!ValidEncodedPath(path) || !seen.Add(path))
                {
                    return false;
                }
                foreach (var index in entry["index"]!.AsArray())
                {
                    var mode = index!["mode"]!.GetValue<string>();
                    var oid = index["oid"]!.GetValue<string>();
                    var stage = index["stage"]!.GetValue<int>();
                    if (mode is not ("100644" or "100755" or "120000") || !Regex.IsMatch(oid, "^[0-9a-f]+$") || stage is < 0 or > 3)
                    {
                        return false;
                    }
                }
                foreach (var status in entry["status"]!.AsArray())
                {
                    var code = status!["code"]!.GetValue<string>();
                    var target = status["target"]!.GetValue<string>();
                    var source = status["source"]?.GetValue<string>();
                    if (code.Length != 2 || !ValidEncodedPath(target) || (source is not null && !ValidEncodedPath(source))
                        || (path != target && path != source))
                    {
                        return false;
                    }
                }
                var working = entry["working"]!.AsObject();
                var type = working["type"]!.GetValue<string>();
                if (type is not ("missing" or "file" or "symlink")
                    || (type != "missing" && !Regex.IsMatch(working["sha256"]!.GetValue<string>(), "^[0-9a-f]{64}$")))
                {
                    return false;
                }
                if (type != "missing")
                {
                    _ = working["mode"]!.GetValue<int>();
                }
            }
            return true;
        }
        catch (Exception exception) when (exception is InvalidOperationException or FormatException or InvalidDataException or NullReferenceException or ArgumentException)
        {
            return false;
        }
    }

    private static bool ValidEncodedPath(string path)
    {
        var raw = Convert.FromBase64String(path);
        if (Convert.ToBase64String(raw) != path)
        {
            return false;
        }
        ValidatePath(raw);
        return true;
    }

    private static string Hash(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static bool IsOperationalError(Exception exception)
    {
        return exception is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException
            or ArgumentException or System.ComponentModel.Win32Exception or JsonException or FormatException;
    }

    private static async Task<(int ExitCode, byte[] Output, string Error)> Git(string root, string[] arguments, bool allowOne = false)
    {
        var result = await Run("git", ["-c", "core.fsmonitor=false", "--no-optional-locks", "-C", root, .. arguments], root);
        if (result.ExitCode != 0 && !(allowOne && result.ExitCode == 1))
        {
            throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed ({result.ExitCode}): {result.Error}");
        }
        return result;
    }

    private static async Task<(int ExitCode, byte[] Output, string Error)> Run(string executable, string[] arguments, string directory)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        start.Environment["GIT_NO_LAZY_FETCH"] = "1";
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {executable}.");
        using var output = new MemoryStream();
        var readOutput = process.StandardOutput.BaseStream.CopyToAsync(output);
        var readError = process.StandardError.ReadToEndAsync();
        await Task.WhenAll(readOutput, process.WaitForExitAsync());
        return (process.ExitCode, output.ToArray(), await readError);
    }

    private sealed class BytePathComparer : IComparer<string>
    {
        internal static BytePathComparer Instance { get; } = new();

        public int Compare(string? x, string? y)
        {
            return Convert.FromBase64String(x!).AsSpan().SequenceCompareTo(Convert.FromBase64String(y!));
        }
    }
}
