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

The runtime client, UI and coordinated rollout are not delivered by this
backend increment. This is a release gate, not evidence of deployment or
acceptance.
