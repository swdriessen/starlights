# Performance investigations

This reference describes telemetry available for investigating Character build
performance. See the [local setup instructions](../../README.md#getting-started)
for starting the application with Aspire.

## Character build telemetry

In the Aspire dashboard, inspect backend traces from
`Starlights.Modules.Characters`. Character edit, calculation and projection
spans contain DND5E5 spans for view evaluation, qualification solving,
class-selection projection, reconciliation and sheet/envelope projection.
View spans include Choice, class Choice, Selection and occurrence counts;
qualification spans include pass counts. These show repeated evaluation
without recording private answers or content.

DND5E5 requests share a bounded, request-local cache of pure build projections
and immutable compiled statistic contributions. Contribution keys include the
output, expression and source; calculated values still use each snapshot's
dependency resolver. Conditional level checks rebuild their independent
occurrence graph and validate saved gains without projecting unrelated
Selection options or sheet presentation. Statistic-dependent requirements
continue to use a full independent calculation.

The same-named meter exports `starlights.character.revisions`, a counter of
committed revision increments. Its only dimension is `character.edit.origin`
(`direct` or `preview`); a confirmed preview counts once, while creation,
preview preparation/cancellation, replay and rejected edits do not count.
Use its rate to inspect aggregate edit frequency. Metrics reset when the
host or process restarts and are operational telemetry, not a durable audit record.
Character identifiers are not metric labels. For an individual Character,
use the existing correlated acceptance logs; acceptance and projection traces
also expose `character.revision`.

## Integration-test output

Integration hosts configure test telemetry separately from their disk/storage
environment:

```csharp
var host = new IntegrationHostBuilder()
    .WithTestEnvironment(environment)
    .WithDriverAssemblies(typeof(MyDriver).Assembly)
    .WithTelemetryEnvironment(telemetry => telemetry
        .WithConsoleActivityProcessor()
        .WithConsoleMetricExporter()
        .WithAspireDashboard())
    .Build();
```

The callback builds an immutable `IntegrationTelemetryEnvironment`. It may
also be built once with `IntegrationTelemetryEnvironmentBuilder.Build()` and
passed to multiple builders through `.WithTelemetryEnvironment(environment)`.
Each call replaces the previous snapshot; combine controls in one callback.
Only settings are shared: each host owns its tracing provider, console
processor and metric reader. `IntegrationTestEnvironment` continues to own
isolated disk storage and has no telemetry responsibilities.

The metric exporter writes cumulative revision
counts once per second and at provider shutdown, with only the approved
`direct`/`preview` origin dimension. It does not print unrelated metrics or
points containing additional attributes. The long refactored Fighter-sheet
scenario enables this through its host setup; `Demo2` needs no metric listener
or scenario-specific metric output.

EF command instrumentation is disabled by default in the test telemetry
environment. This mode replaces the host's public tracing-provider registration
before startup with test tracing for application, ASP.NET and HTTP operations;
it does not claim parity with production tracing configuration. Integration
hosts use local console logging instead of the production Serilog OTLP sink,
avoiding collector retry and flush waits during disposal. Caller-supplied
logging providers remain available; browser environments retain their logging
override. Production metrics remain registered. To verify actual production EF tracing,
opt into `.WithEntityFrameworkCoreInstrumentation()` on the telemetry builder.
That mode retains the production provider and its original
`EnrichWithIDbCommand` callback unchanged.

EF diagnostic subscriptions are process-wide. Every application host in a
parallel test process must omit EF instrumentation to avoid competing
subscriptions; the retained Character factory uses the same harness attachment
for this reason. Tests explicitly enabling EF must run exclusively with one EF
subscriber, or in separate processes. `Demo2` retains all production trace
privacy and parentage assertions and is method-exclusive; the other Fighter
journeys remain method-parallel.

Activity sources, meters and console output are also process-wide. Separate
provider ownership does not make their observations host-local. Correlate trace
assertions by trace ID, and retain narrowly exclusive tests that capture console
output or assert global metric streams. Aspire settings are applied per host
without changing process environment; signal-specific conflicting OTLP
environment variables are rejected.
