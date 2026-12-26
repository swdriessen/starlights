namespace Starlights.RuleSets.DND5E5.Building;

// Kind is grant, option, or answer; Id is local to the actual parent.
internal sealed record AuthoredOwnerEdge(string Kind, string Id, string TargetElementId);
