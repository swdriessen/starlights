namespace Starlights.Modules.Characters.Domain.Building;

/// <summary>
/// Identifies a stable domain value involved in a build diagnostic.
/// </summary>
public sealed record DiagnosticSubject(string Kind, string Id, string? OriginId);
