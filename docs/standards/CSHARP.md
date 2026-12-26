# C# standard

## Contents

- [Features and responsibilities](#features-and-responsibilities)
- [Names and files](#names-and-files)
- [Clean code principles](#clean-code-principles)
- [Style and verification](#style-and-verification)

These requirements apply to new and changed C# code, including agent-authored code.
Existing deviations are migration work, not precedent.
Inventory unrelated existing issues separately instead of expanding a task into
an unrequested refactor.

## Features and responsibilities

- Organize implementation by vertical feature slice. Give each distinct API
  operation a feature folder and colocate its Minimal API endpoint, contracts,
  validation and handler where practical. A small composition method can
  register routes; feature implementations belong in their slices.
- Keep orchestration and components focused on cohesive responsibilities.
  Separate independently changing behavior when doing so makes ownership and
  changes clearer; keep it together when splitting would add complexity without
  a meaningful boundary. For non-Web API services, use strategies or other
  polymorphism for genuine variation, not an interface or class for every
  conditional. For Web API services, follow the service-layer boundary in
  [architecture standard](./ARCHITECTURE.md#design-and-ownership).
- Let each feature own its dispatch rather than requiring a shared switch to
  change for every new request type. A small switch over stable, related
  alternatives can still be the clearest solution.
- Place genuinely shared code under the nearest common feature in a folder named
  for its responsibility. Prefer independent implementations over sharing
  when the behaviors are likely to diverge and coupling would risk breaking
  another feature. Avoid generic catch-all helper folders.
- Organize existing and new Ruleset code by cohesive domain concepts; do not
  keep unrelated implementations flat merely because their types are public.
  Add folders when they clarify ownership rather than for every class. Prefer
  namespaces that follow folders for new implementation types. When a refactor
  must retain a public namespace, move files without changing that namespace or
  use a narrow `.editorconfig` exception for those files; do not let
  IDE0130 alone veto folder organization.
- Generally mirror feature or domain folders in focused tests. Integration and
  end-to-end tests may span multiple features.

## Names and files

- Name each C# class file after its class and keep one class per file. Classes
  with the same base name and different generic arities may share that file
  (for example `Example<T>` and `Example<T1, T2>` in `Example.cs`). Generated
  code and partial classes may require exceptions.
- Name behavior types for the responsibility or operation they perform, and
  data types for the facts or decisions they represent. A content-defined class
  does not by itself require a matching implementation class or hierarchy;
  include a class name in behavior code only when that behavior is genuinely
  class-specific.
- Within a Ruleset project, omit the Ruleset name from class names when its
  namespace already supplies that context. Use a distinguishing name when
  necessary to avoid genuine ambiguity. Apply this rule to existing
  implementations during a requested refactor, not only to new classes.
  Migrate in-repository callers when renaming; do not add compatibility classes
  for old names. A public CLR rename may break external callers: if preserving
  that API is required, ask before choosing between retaining the old identity
  and explicitly authorizing a breaking rename. Until decided, preserve the
  identity and continue independent work. Check runtime lookups and serialized
  data separately; preserve and test required payloads without assuming the old
  CLR type is needed.

## Clean code principles

Apply these principles associated with Robert C. Martin as strong design
guidelines within the assigned scope. Numeric targets are review signals, not
mechanical limits; preserve cohesive responsibilities, explicit dependencies and
documented behavior.

- **Boy Scout Rule:** Leave changed code clearer than you found it. Fix small,
  directly related smells in touched code when the cleanup preserves behavior
  and remains within scope. Record unrelated or risky cleanup separately rather
  than expanding the task.
- **Meaningful names:** Choose intention-revealing, pronounceable names that
  explain their role without mental mapping. Avoid obscure abbreviations,
  type encodings and names such as `data` or `temp` when a domain name is
  available. Retain established domain terms and widely understood technical
  abbreviations where they are clearer.
- **Small functions:** A function should do one thing, do it well and express
  one level of abstraction. Aim for fewer than 20 lines of function body.
  Extract meaningful responsibilities rather than splitting cohesive logic
  into trivial wrappers solely to meet the target.
- **Command-query separation:** Separate state-changing commands from queries
  that answer questions. Queries must not change domain or persisted business
  state.
  Commands may return their documented outcome, such as an identifier,
  acceptance receipt or authoritative snapshot; this does not make them queries
  or permit hidden mutations in a lookup.
- **Minimal arguments:** Aim for zero to two function arguments. With three or
  more, consider whether related values form a well-named parameter object.
  Framework-bound endpoint signatures, explicit technical dependencies such as
  cancellation tokens and DI constructors may exceed this target. Keep
  dependencies visible rather than hiding them in catch-all bundles.
  Aim for no more than eight parameters in a constructor. Treat a larger
  parameter list as a prompt to reconsider the design, not as an absolute
  prohibition. Group related primitive values into a cohesive value object or
  record when that better represents the domain (for example, use a `Point`
  with `X` and `Y` instead of separate `x` and `y` parameters). Do not group
  unrelated values solely to reduce the parameter count.
- **No hidden side effects:** A name that implies a check or lookup must not
  conceal unexpected state changes. Make mutations explicit in the operation's name and
  contract, including effects on referenced mutable objects.
- **Comments as a last resort:** Express intent through clear function and
  variable names. Implementation comments should explain why a non-obvious
  business rule or workaround is necessary, rather than narrating the code.
  Required XML API documentation and Arrange-Act-Assert test labels remain
  mandatory.
- **F.I.R.S.T. unit tests:** Follow the
  [unit-test design principles](./TESTING.md#unit-test-design) in the testing
  standard; it owns test focus, isolation and validation requirements.

## Style and verification

- Prefer immutable values, explicit access modifiers, nullable reference types,
  async I/O and constructor injection. Trust non-nullable DI parameters; add
  null checks only where runtime input requires them.
- When creating or updating extension methods, declare them in C# 14
  `extension(...)` blocks. Preserve existing signatures, receiver semantics and
  behavior when converting methods.
- Classes with more than three constructor parameters must use explicit
  constructors rather than primary constructors. This is a constructor-syntax
  requirement, separate from the argument-count design targets; it does not
  apply to positional records or structs.
- When changing source generators, retain analyzer references in generator tests.

- Add XML summaries to public types and members; use `<inheritdoc />` when
  implementing documented interfaces. Write summaries on separate lines, even
  when short, and leave a blank line between adjacent members so a summary
  does not immediately follow the preceding member:

  ```csharp
  /// <summary>
  /// Example.
  /// </summary>
  public string Example { get; }

  /// <summary>
  /// Another example.
  /// </summary>
  public string AnotherExample { get; }
  ```

- Treat `.editorconfig` as the source of truth for configured style preferences
  and severities. Use braces for applicable control-flow statements, including
  `if`, `else`, loops and `using` statements.
- Use explicit guard clauses and early returns for invalid runtime inputs and
  missing required state. Check prerequisites before dependent work; each guard
  must immediately throw or return the appropriate error, using braces. Keep
  validation separate from assignments, constructor arguments and conditional
  expressions, and keep the happy path unnested. When restructuring existing
  checks, preserve exception types, messages, error responses and evaluation
  order.

  ```csharp
  var requestToken = tokens.RequestToken;
  if (requestToken is null)
  {
      throw new InvalidOperationException("No antiforgery token was generated.");
  }
  ```

- Exclude EF migration files and other generated files from style and naming
  cleanup; do not edit them by hand to satisfy analyzer rules.
- Resolve warnings introduced by the change and warnings in changed code before
  completion; report unrelated pre-existing warnings rather than fixing them
  incidentally. Use judgment for suggestions and silent preferences, favoring
  consistency with nearby code.
- For ordinary value selection, prefer simple conditional expressions for a
  clear two-branch choice; use guard clauses for validation and failure paths.
  Prefer readable control flow over dense or nested expressions.
- Apply this guidance during behavior-preserving refactoring as well as new
  work; preserve external contracts and verify behavior when moving or renaming
  code.
