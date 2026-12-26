using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Starlights.Cli.Tests;

[TestClass]
public sealed class RepositorySnapshotTests
{
    [TestMethod]
    public async Task CaptureAndCompare_ReportWorkingIndexRenameAndIgnoredFiles()
    {
        // arrange
        using var repo = new SnapshotFixture();
        await repo.Git("init", "-q");
        await repo.Git("config", "user.name", "Snapshot Test");
        await repo.Git("config", "user.email", "snapshot@example.invalid");
        File.WriteAllText(Path.Combine(repo.Root, "old.txt"), "initial");
        File.WriteAllText(Path.Combine(repo.Root, ".gitignore"), "ignored.txt\n");
        await repo.Git("add", ".");
        await repo.Git("commit", "-qm", "initial");

        // act
        var before = await repo.Cli("snapshot", "capture", repo.Root);
        await repo.Git("mv", "old.txt", "renamed.txt");
        File.WriteAllText(Path.Combine(repo.Root, "renamed.txt"), "changed");
        File.WriteAllText(Path.Combine(repo.Root, "é 雪.txt"), "untracked");
        File.WriteAllText(Path.Combine(repo.Root, "ignored.txt"), "ignored");
        var after = await repo.Cli("snapshot", "capture", repo.Root);

        // assert
        Assert.AreEqual(0, before.ExitCode, before.Error);
        Assert.AreEqual(0, after.ExitCode, after.Error);
        using var manifest = JsonDocument.Parse(after.Output);
        var entries = manifest.RootElement.GetProperty("manifest").GetProperty("paths");
        var renamed = entries.EnumerateArray().Single(e => Decode(e) == "renamed.txt");
        var rename = renamed.GetProperty("status").EnumerateArray().Single(s => s.GetProperty("code").GetString()!.Contains('R'));
        Assert.AreEqual("old.txt", Encoding.UTF8.GetString(Convert.FromBase64String(rename.GetProperty("source").GetString()!)));
        Assert.AreEqual("renamed.txt", Encoding.UTF8.GetString(Convert.FromBase64String(rename.GetProperty("target").GetString()!)));
        Assert.AreEqual("d67e2e944994496c8d8ec76eed0cf9f09679448d584b532bebf941852a37f5ed", renamed.GetProperty("working").GetProperty("sha256").GetString());
        Assert.AreEqual("100644", renamed.GetProperty("index")[0].GetProperty("mode").GetString());
        Assert.Contains("é 雪.txt", entries.EnumerateArray().Select(Decode));
        Assert.DoesNotContain("ignored.txt", entries.EnumerateArray().Select(Decode));
        var left = Path.Combine(repo.Parent, "before.json");
        var right = Path.Combine(repo.Parent, "after.json");
        File.WriteAllText(left, before.Output);
        File.WriteAllText(right, after.Output);
        var comparison = await repo.Cli("snapshot", "compare", left, right);
        Assert.AreEqual(1, comparison.ExitCode, comparison.Error);
        Assert.Contains("renamed.txt", comparison.Output);
    }

    [TestMethod]
    public async Task Compare_IdentifiesChangedWorkingState()
    {
        // arrange
        using var repo = new SnapshotFixture();
        await repo.Git("init", "-q");
        await repo.Git("config", "user.name", "Snapshot Test");
        await repo.Git("config", "user.email", "snapshot@example.invalid");
        File.WriteAllText(Path.Combine(repo.Root, "tracked.txt"), "before");
        await repo.Git("add", ".");
        await repo.Git("commit", "-qm", "initial");
        var before = await repo.Cli("snapshot", "capture", repo.Root);
        File.WriteAllText(Path.Combine(repo.Root, "tracked.txt"), "after");
        var after = await repo.Cli("snapshot", "capture", repo.Root);
        Assert.AreEqual(0, before.ExitCode, before.Error);
        Assert.AreEqual(0, after.ExitCode, after.Error);
        var left = Path.Combine(repo.Parent, "before.json");
        var right = Path.Combine(repo.Parent, "after.json");
        File.WriteAllText(left, before.Output);
        File.WriteAllText(right, after.Output);

        // act
        var result = await repo.Cli("snapshot", "compare", left, right);

        // assert
        Assert.AreEqual(1, result.ExitCode, result.Error);
        using var comparison = JsonDocument.Parse(result.Output);
        var change = comparison.RootElement.GetProperty("changes").EnumerateArray()
            .Single(item => item.GetProperty("path").GetString() == "tracked.txt");
        Assert.Contains("working", change.GetProperty("fields").EnumerateArray().Select(item => item.GetString()));
    }

    [TestMethod]
    public async Task Capture_RejectsNonUtf8GitPathWithFallbackDiagnostic()
    {
        // arrange
        using var repo = new SnapshotFixture();
        await repo.Git("init", "-q");
        File.WriteAllText(Path.Combine(repo.Root, "blob.txt"), "content");
        var oid = (await repo.GitOutput("hash-object", "-w", "blob.txt")).Trim();
        var record = Encoding.ASCII.GetBytes($"100644 {oid} 0\tbad-").Concat(new byte[] { 0xff, 0 }).ToArray();
        await repo.GitWithBytes(record, "update-index", "-z", "--index-info");

        // act
        var result = await repo.Cli("snapshot", "capture", repo.Root);

        // assert
        Assert.AreEqual(2, result.ExitCode);
        Assert.Contains("Non-UTF-8", result.Error);
        Assert.Contains("tools/repository-snapshot.mjs", result.Error);
    }

    [TestMethod]
    public async Task Capture_FailsWhenRepositoryChangesBetweenPasses()
    {
        // arrange
        using var repo = new SnapshotFixture();
        await repo.Git("init", "-q");
        await repo.Git("config", "user.name", "Snapshot Test");
        await repo.Git("config", "user.email", "snapshot@example.invalid");
        File.WriteAllText(Path.Combine(repo.Root, ".gitattributes"), "trigger.txt filter=bump\n");
        File.WriteAllText(Path.Combine(repo.Root, "trigger.txt"), "initial");
        File.WriteAllText(Path.Combine(repo.Root, "watched.txt"), "initial");
        await repo.Git("add", ".");
        await repo.Git("commit", "-qm", "initial");
        var first = Path.Combine(repo.Parent, "first");
        var second = Path.Combine(repo.Parent, "second");
        var marker = Path.Combine(repo.Parent, "marker");
        var watched = Path.Combine(repo.Root, "watched.txt");
        var script = Path.Combine(repo.Parent, "filter.sh");
        File.WriteAllText(first, "first change");
        File.WriteAllText(second, "second change");
        static string ShellPath(string path)
        {
            return "'" + path.Replace('\\', '/').Replace("'", "'\\''", StringComparison.Ordinal) + "'";
        }
        File.WriteAllText(script, $"cat\nif test -f {ShellPath(marker)}; then cp {ShellPath(second)} {ShellPath(watched)}; else cp {ShellPath(first)} {ShellPath(watched)}; touch {ShellPath(marker)}; fi\n");
        await repo.Git("config", "filter.bump.clean", $"sh {ShellPath(script)}");
        File.WriteAllText(Path.Combine(repo.Root, "trigger.txt"), "changed");
        File.SetLastWriteTimeUtc(Path.Combine(repo.Root, "trigger.txt"), DateTime.UtcNow.AddMinutes(-5));

        // act
        var result = await repo.Cli("snapshot", "capture", repo.Root);

        // assert
        Assert.AreEqual(2, result.ExitCode, result.Error);
        Assert.Contains("Repository changed during capture", result.Error);
        Assert.AreEqual(string.Empty, result.Output);
    }

    [TestMethod]
    public async Task Capture_IncludesUnmergedIndexStages()
    {
        // arrange
        using var repo = new SnapshotFixture();
        await repo.Git("init", "-q");
        File.WriteAllText(Path.Combine(repo.Root, "blob.txt"), "content");
        var oid = (await repo.GitOutput("hash-object", "-w", "blob.txt")).Trim();
        var input = string.Join('\n', Enumerable.Range(1, 3).Select(stage => $"100644 {oid} {stage}\tconflict.txt")) + "\n";
        await repo.GitWithInput(input, "update-index", "--index-info");

        // act
        var result = await repo.Cli("snapshot", "capture", repo.Root);

        // assert
        Assert.AreEqual(0, result.ExitCode, result.Error);
        using var snapshot = JsonDocument.Parse(result.Output);
        var entry = snapshot.RootElement.GetProperty("manifest").GetProperty("paths").EnumerateArray().Single(e => Decode(e) == "conflict.txt");
        Assert.AreSequenceEqual(new[] { 1, 2, 3 }, entry.GetProperty("index").EnumerateArray().Select(e => e.GetProperty("stage").GetInt32()));
        Assert.AreEqual("missing", entry.GetProperty("working").GetProperty("type").GetString());
    }

    [TestMethod]
    public async Task Capture_RejectsLinkedParentInsteadOfReadingOutsideRepository()
    {
        // arrange
        using var repo = new SnapshotFixture();
        await repo.Git("init", "-q");
        File.WriteAllText(Path.Combine(repo.Root, "blob.txt"), "index");
        var oid = (await repo.GitOutput("hash-object", "-w", "blob.txt")).Trim();
        await repo.Git("update-index", "--add", "--cacheinfo", $"100644,{oid},linked/secret.txt");
        var outside = Directory.CreateDirectory(Path.Combine(repo.Parent, "outside")).FullName;
        File.WriteAllText(Path.Combine(outside, "secret.txt"), "outside");
        var link = Path.Combine(repo.Root, "linked");
        if (OperatingSystem.IsWindows())
        {
            await repo.CreateJunction(link, outside);
        }
        else
        {
            Directory.CreateSymbolicLink(link, outside);
        }

        // act
        var result = await repo.Cli("snapshot", "capture", repo.Root);

        // assert
        Assert.AreEqual(2, result.ExitCode);
        Assert.Contains("Symlink parent unsupported", result.Error);
    }

    [TestMethod]
    public async Task Capture_ResolvesRelativeRepositoryAgainstCurrentDirectory()
    {
        // arrange
        using var repo = new SnapshotFixture();
        await repo.Git("init", "-q");

        // act
        var result = await repo.CliFromParent("snapshot", "capture", "repo");

        // assert
        Assert.AreEqual(0, result.ExitCode, result.Error);
        using var snapshot = JsonDocument.Parse(result.Output);
        Assert.StartsWith("unborn:", snapshot.RootElement.GetProperty("manifest").GetProperty("head").GetString());
    }

    [TestMethod]
    public async Task Compare_RejectsMalformedManifestEvenWithMatchingFingerprint()
    {
        // arrange
        using var repo = new SnapshotFixture();
        await repo.Git("init", "-q");
        File.WriteAllText(Path.Combine(repo.Root, "item.txt"), "content");
        var capture = await repo.Cli("snapshot", "capture", repo.Root);
        Assert.AreEqual(0, capture.ExitCode, capture.Error);
        var snapshot = JsonNode.Parse(capture.Output)!.AsObject();
        var manifest = snapshot["manifest"]!.AsObject();
        manifest["paths"]![0]!["path"] = "not-base64";
        snapshot["fingerprint"] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(manifest.ToJsonString())));
        var file = Path.Combine(repo.Parent, "invalid.json");
        File.WriteAllText(file, snapshot.ToJsonString());

        // act
        var result = await repo.Cli("snapshot", "compare", file, file);

        // assert
        Assert.AreEqual(2, result.ExitCode);
        Assert.Contains("corrupt", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task Compare_RejectsIncompatibleAndCorruptedSnapshots()
    {
        // arrange
        using var repo = new SnapshotFixture();
        await repo.Git("init", "-q");
        var capture = await repo.Cli("snapshot", "capture", repo.Root);
        Assert.AreEqual(0, capture.ExitCode, capture.Error);
        var valid = Path.Combine(repo.Parent, "valid.json");
        var incompatible = Path.Combine(repo.Parent, "old.json");
        var corrupt = Path.Combine(repo.Parent, "corrupt.json");
        File.WriteAllText(valid, capture.Output);
        File.WriteAllText(incompatible, "{\"algorithm\":\"starlights-repository-snapshot-sha256-v2\"}");
        using var document = JsonDocument.Parse(capture.Output);
        var fingerprint = document.RootElement.GetProperty("fingerprint").GetString()!;
        File.WriteAllText(corrupt, capture.Output.Replace(fingerprint, new string('0', 64), StringComparison.Ordinal));

        // act
        var match = await repo.Cli("snapshot", "compare", valid, valid);
        var wrongVersion = await repo.Cli("snapshot", "compare", valid, incompatible);
        var damaged = await repo.Cli("snapshot", "compare", valid, corrupt);

        // assert
        Assert.AreEqual(0, match.ExitCode, match.Error);
        Assert.AreEqual(2, wrongVersion.ExitCode);
        Assert.Contains("Incompatible", wrongVersion.Error);
        Assert.AreEqual(2, damaged.ExitCode);
        Assert.Contains("corrupt", damaged.Error, StringComparison.OrdinalIgnoreCase);
    }

    private static string Decode(JsonElement entry)
    {
        return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(entry.GetProperty("path").GetString()!));
    }

    private sealed class SnapshotFixture : IDisposable
    {
        internal SnapshotFixture()
        {
            Parent = Directory.CreateTempSubdirectory("starlights-snapshot-").FullName;
            Root = Directory.CreateDirectory(Path.Combine(Parent, "repo")).FullName;
        }

        internal string Parent { get; }
        internal string Root { get; }

        internal async Task Git(params string[] args)
        {
            var result = await Run("git", args);
            Assert.AreEqual(0, result.ExitCode, result.Error);
        }

        internal async Task<string> GitOutput(params string[] args)
        {
            var result = await Run("git", args);
            Assert.AreEqual(0, result.ExitCode, result.Error);
            return result.Output;
        }

        internal async Task GitWithInput(string input, params string[] args)
        {
            var result = await Run("git", args, input: input);
            Assert.AreEqual(0, result.ExitCode, result.Error);
        }

        internal async Task GitWithBytes(byte[] input, params string[] args)
        {
            var start = new ProcessStartInfo("git")
            {
                WorkingDirectory = Root,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
            start.Environment["GIT_CONFIG_GLOBAL"] = Path.Combine(Parent, "no-global-config");
            start.Environment["GIT_TERMINAL_PROMPT"] = "0";
            foreach (var arg in args)
            {
                start.ArgumentList.Add(arg);
            }
            using var process = Process.Start(start)!;
            await process.StandardInput.BaseStream.WriteAsync(input);
            process.StandardInput.Close();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.AreEqual(0, process.ExitCode, await error);
        }

        internal async Task CreateJunction(string link, string target)
        {
            var result = await Run("cmd.exe", ["/c", "mklink", "/J", link, target]);
            Assert.AreEqual(0, result.ExitCode, result.Error);
        }

        internal Task<(int ExitCode, string Output, string Error)> Cli(params string[] args)
        {
            return Run("dotnet", [typeof(SmokeOptions).Assembly.Location, .. args]);
        }

        internal Task<(int ExitCode, string Output, string Error)> CliFromParent(params string[] args)
        {
            return Run("dotnet", [typeof(SmokeOptions).Assembly.Location, .. args], Parent);
        }

        private async Task<(int ExitCode, string Output, string Error)> Run(string program, string[] args, string? directory = null, string? input = null)
        {
            var start = new ProcessStartInfo(program)
            {
                WorkingDirectory = directory ?? Root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = input is not null,
                UseShellExecute = false
            };
            start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
            start.Environment["GIT_CONFIG_GLOBAL"] = Path.Combine(Parent, "no-global-config");
            start.Environment["GIT_TERMINAL_PROMPT"] = "0";
            foreach (var arg in args)
            {
                start.ArgumentList.Add(arg);
            }
            using var process = Process.Start(start)!;
            if (input is not null)
            {
                await process.StandardInput.WriteAsync(input);
                process.StandardInput.Close();
            }
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            return (process.ExitCode, await stdout, await stderr);
        }

        public void Dispose()
        {
            foreach (var file in Directory.EnumerateFiles(Parent, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
            Directory.Delete(Parent, recursive: true);
        }
    }
}
