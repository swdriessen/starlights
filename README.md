# Project Starlights

Starlights is a work-in-progress online toolset for tabletop role-playing games.
Its initial focus is a character builder for Dungeons & Dragons, inspired by
[Aurora](https://www.aurorabuilder.com), my original Windows application.
There is no public website yet.

If you'd like to see the project grow, please consider giving it a star :star:
— thank you!

## Contents

- [Getting started](#getting-started)
  - [Prerequisites](#prerequisites)
  - [Configure a demo account](#configure-a-demo-account)
  - [Run the application](#run-the-application)
- [Architecture](#architecture)
- [Agentic workflow](#agentic-workflow)
- [Acknowledgements](#acknowledgements)
- [License](#license)

## Getting started

### Prerequisites

- [.NET 11 SDK](https://dotnet.microsoft.com/download), as selected by
  [global.json](global.json).
- [Aspire CLI](https://aspire.dev/get-started/install-cli/), version 17.0.0 or later.
- [Node.js](https://nodejs.org/) 24 or later.
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) or a
  compatible container runtime, running locally.
- [Git](https://git-scm.com/) for the setup commands below.
- [PowerShell](https://learn.microsoft.com/powershell/scripting/install/installing-powershell)
  7.2 or later (`pwsh`) to install the Starlights CLI and run the test timing
  benchmarks and improvement scan for development and verification.

Clone the repository and enter it:

```shell
git clone https://github.com/swdriessen/starlights.git
cd starlights
```

### Configure a demo account

The builder requires an account. Register through the account app, or
optionally create a demo account. To use the demo account, set a local demo
password at the masked prompt before starting Aspire:

```shell
aspire secret set DemoAccount:Password
```

Use at least six characters, including an uppercase letter, a lowercase
letter, a digit and a non-alphanumeric character. Aspire stores the secret in
the local Development secrets file; protect access to your machine and
dashboard.

Aspire 17 imports existing .NET user secrets the first time its Development
secrets file is created. After that, use `aspire secret set` rather than
`dotnet user-secrets` to update the password used by Aspire.

### Run the application

From the repository root, install the frontend workspace dependencies and
start Aspire:

```shell
cd src/frontend
npm ci
npm run build:packages
cd ../..
aspire run
```

Open the Aspire dashboard URL shown in the terminal. The AppHost starts SQL
Server and Azurite, applies migrations, and runs the backend and frontend
applications. Development data persists locally.

Open `http://starlights.dev.localhost/` for the landing page,
`/account` for account operations and `/builder` for the builder. These
paths share one origin and session; direct frontend ports do not. Registration
emails appear in the **mailpit** resource in the Aspire dashboard.

To use the optional demo account, wait for **backend** to run, then select
**Create demo account** on its dashboard resource and sign in as `demo`
using the password you set. If the account already exists,
creation fails and changing the secret does not change its password; see
[account administration](docs/reference/LOCAL-OPERATIONS.md#account-administration).

For development commands, tests and a disposable verification environment, see
the [development and verification reference](docs/reference/DEVELOPMENT.md).
For CLI installation and usage, see the [Starlights CLI README](tools/starlights-cli/README.md).

## Architecture

Starlights is a modular monolith with an ASP.NET Core backend and React,
TypeScript and Vite frontends. Modules own capabilities such as Identity,
Characters and private files; Ruleset-specific mechanics are separated from
shared Character functionality. SQL Server stores application data and
Azurite emulates blob storage locally.

See the [architecture standard](docs/standards/ARCHITECTURE.md), the
[product specification](docs/specifications/SPECIFICATION.md) and the
[roadmap](docs/ROADMAP.md) for the intended design and current progress.

## Agentic workflow

The project uses a local agent workflow: an implementer develops a slice and an
independent verifier reviews it. Small, scoped changes can be handled directly.
See the [workflow overview](docs/agentic-workflow/README.md) for roles and
entry points, and the [documentation index](docs/README.md) for the complete
set of project documents. Agent skills can have task-specific prerequisites:
PDF work uses Python libraries, while Playwright and shadcn work use Node
package runners. Check the applicable skill before using those workflows; none
of these are required to run Starlights locally.

## Acknowledgements

This project builds on my experience developing
[Aurora](https://www.aurorabuilder.com), a character builder for Windows.

## License

This project is being developed in the open under the [MIT License](LICENSE).
