# Migration Scripts

This directory contains PowerShell helpers for adding Entity Framework Core
migrations during local development. Run them from the repository root; their
project paths are relative to that working directory.

## Prerequisites

- .NET SDK (repo pins a version via `global.json`)
- EF Core CLI (`dotnet-ef`) 11.0.0 installed as a global tool to match the repository's EF Core version

The SDK is selected by [global.json](../../global.json); the EF Core version
is defined by `EntityFrameworkCoreVersion` in
[Directory.Packages.props](../../Directory.Packages.props). Recheck that value
before installing or updating the tool; the commands below match 11.0.0.

## Install / update `dotnet-ef`

List installed global tools:

```bash
dotnet tool list --global
```

Install (if missing):

```bash
dotnet tool install --global dotnet-ef --version 11.0.0
```

Update (if already installed):

```bash
dotnet tool update --global dotnet-ef --version 11.0.0
```

## Add a migration

From the repository root in PowerShell:

```powershell
.\tools\migrations\migrate-elements-context.ps1 -Name DescribeElementsChange
.\tools\migrations\migrate-characters-context.ps1 -Name DescribeCharactersChange
```

Choose the script for the affected module; these are separate examples, not
two required steps. Omitting `-Name` prompts for a migration name.

- [Elements helper](migrate-elements-context.ps1) targets `ElementsContext`.
- [Characters helper](migrate-characters-context.ps1) targets `CharactersContext`.

Both helpers add migration files under the target project's `Migrations`
directory; they do not apply migrations to a database. They print caught
failures, so do not treat their process exit alone as proof that generation
succeeded. Inspect the output and generated migration before proceeding.

These scripts do not cover Identity or FileManagement. Follow each owning
module's existing migration layout for those changes. Local Aspire startup
applies migrations through the module migration workers; see the
[local setup instructions](../../README.md#initial-setup). Access to a running
database is not permission to migrate or reset it.
