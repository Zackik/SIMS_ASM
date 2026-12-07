# Repository Guidelines

## Project Structure & Module Organization

`BTEC.sln` is the solution entry point. The ASP.NET Core MVC app is in `SIMS/`: `Controllers/` handles requests, `Models/` holds domain and view models, `Services/` contains business logic and CSV persistence, `Views/` contains Razor pages, and `wwwroot/` holds CSS and image assets. Runtime CSV files live in `SIMS/data/`. The xUnit test project is `SIMS.Tests/`; it currently contains student service tests with in-memory collaborators.

## Build, Test, and Development Commands

Run these from the repository root with the .NET 8 SDK installed:

```bash
dotnet restore BTEC.sln
dotnet build BTEC.sln
dotnet test BTEC.sln --configuration Release
dotnet run --project SIMS/SIMS.csproj
```

Restore resolves NuGet packages, build compiles both projects, test runs the xUnit suite, and run starts the MVC app at the local URL printed in the terminal.

## Coding Style & Naming Conventions

Follow the existing C# style: four-space indentation, nullable reference types enabled, file-scoped namespaces where used, PascalCase for types and public members, and descriptive async method names ending in `Async`. Keep controllers focused on HTTP and authorization; put reusable business rules in services. Name tests by method and behavior, such as `SaveAsync_RejectsDuplicateEmailWithoutSaving`. In Razor, keep views grouped by controller under `Views/` and shared partials clearly named with a leading underscore.

## Testing Guidelines

Tests use xUnit (`[Fact]` and `[Theory]`) and should exercise behavior through service interfaces with fakes rather than editing runtime CSV data. Add or update tests for business rule changes, especially validation, duplicate handling, identity lookup, and persistence coordination. Run `dotnet test BTEC.sln --configuration Release` before submitting.

## Data, Configuration, and Security

`SIMS/Services/CsvStore.cs` manages local CSV persistence. Back up `SIMS/data/` before manual changes and stop the app before editing those files. Do not commit real credentials or personal data; demo accounts documented in `SIMS/README.md` are for local use only. Put environment-specific settings in user secrets or environment variables.

## Commits and Pull Requests

Git history is unavailable in this checkout, so no existing commit format could be confirmed. Use short imperative commit subjects (for example, `Add course search validation`). PRs should explain the user-visible change, list validation performed, link related issues when applicable, and include screenshots for UI changes.
