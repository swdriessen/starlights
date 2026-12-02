# Truesight response rollout gate

The DND 1.3.0 advancement envelope adds `partialResults.featSenses`.
Older clients validating the DND schema with `additionalProperties: false`
can reject the entire response. Do not deploy or expose this server change to
such clients until the generated client and its DND conditional runtime
validator and Senses presentation are released together, or a separately
approved compatibility mechanism protects those clients.

The field is omitted for 1.0.0–1.2.0, null while processing is pending or
failed, and an array when 1.3.0 processing is ready. It is only the Fighter
feat-derived slice, not an exhaustive senses list. An unresolved candidate
is not a granted sense. A current resolved result does not imply a complete
generic sheet. OpenAPI types alone do not validate these conditional rules.

The generated [TypeScript contracts](src/generated/schema.d.ts) and
[DND JSON schema](src/generated/dnd-envelope.schema.json),
[conditional runtime validator](../../apps/builder-app/src/features/characters/dnd-envelope.ts)
and [Fighter Senses presentation](../../apps/builder-app/src/features/characters/dnd-advancement.tsx)
are implemented together in this checkout. Their presence does not establish
deployment coordination or compatibility with an already running older client.
This is a release requirement, not an enforced server, build or deployment
gate: this server emits the field without checking client compatibility.
Do not expose it to older strict clients.

An enforceable alternative needs an independently approved compatibility
mechanism or coordinated release control. A server-side denial mechanism,
if selected, must check before any edit commits as well as before reads;
checking only response serialization could persist a change and then fail its
response. No such mechanism or deployment control is supplied here.
