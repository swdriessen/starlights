# Performance investigations

This reference describes telemetry available for investigating Character build
performance. See the [local setup instructions](../../README.md#running-locally)
for starting the application with Aspire.

## Character build telemetry

In the Aspire dashboard, inspect backend traces from
`Starlights.Modules.Characters`. Character edit, calculation and projection
spans contain DND5E5 spans for view evaluation, qualification solving,
class-selection projection, reconciliation and sheet/envelope projection.
View spans include Choice, class Choice, Selection and occurrence counts;
qualification spans include pass counts. These show repeated evaluation
without recording private answers or content.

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

Integration hosts may opt into `.WithConsoleMetricExporter()` alongside
`.WithConsoleActivityProcessor()`. The exporter writes cumulative revision
counts once per second and at provider shutdown, with only the approved
`direct`/`preview` origin dimension. It does not print unrelated metrics or
points containing additional attributes. The long refactored Fighter-sheet
scenario enables this through its host setup; `Demo2` needs no metric listener
or scenario-specific metric output.
