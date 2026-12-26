namespace Starlights.Integration;

/// <summary>Dynamic origins owned by an isolated Aspire browser test.</summary>
public sealed record AspireBrowserEndpoints(Uri Gateway, Uri Mailpit);
