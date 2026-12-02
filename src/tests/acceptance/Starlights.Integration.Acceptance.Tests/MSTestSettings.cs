using System.Diagnostics.CodeAnalysis;

[assembly: ExcludeFromCodeCoverage]
// FastEndpoints uses process-wide configuration while each scenario creates a host.
// Concurrent hosts can race while making its JSON serializer options read-only.
[assembly: DoNotParallelize]
