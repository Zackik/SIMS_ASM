# SIMS — Student Information Management System

A starter ASP.NET Core MVC application for a BTEC Unit 20 project. It demonstrates role-based authentication, student/course management, CSV persistence, dependency injection, service interfaces, and a responsive Bootstrap UI.

## Requirements
- .NET 8 SDK
- Visual Studio 2022 or VS Code

Check the SDK:
```bash
dotnet --info
```

## Run
From the folder containing `SIMS.csproj`:
```bash
dotnet restore
dotnet run
```
Open the local URL printed by `dotnet run`. If HTTPS development certificates are not configured, use the HTTP URL printed in the terminal.

## Run the student unit tests

The solution includes an xUnit project that tests student search, identity lookup, validation, duplicate handling, normalization, updates and deletion coordination without accessing the CSV files.

From the repository root:
```bash
dotnet test BTEC.sln --configuration Release
```

In Visual Studio, open `BTEC.sln`, wait for package restore, then open **Test > Test Explorer** and select **Run All**. To capture assignment evidence, run the app, open **Students**, capture a representative student page, and separately capture Test Explorer with the test totals visible.

## Demo accounts
| Role | Username | Password |
|---|---|---|
| Administrator | `admin` | `Admin123!` |
| Teacher | `teacher` | `Teacher123!` |
| Student | `student` | `Student123!` |

The demo passwords are for local demonstration only. Change them before any real deployment. Passwords are stored as hashes, not plaintext.

## Data
CSV files are initialized in `data/` on first run:
- `users.csv`
- `students.csv`
- `courses.csv`
- `marks.csv`

Back up these files before manual edits. Stop the app before editing CSV files. This project uses a process-local write lock and temporary-file replacement, but CSV is not a transactional database and does not provide robust multi-process concurrency or relational integrity.

## Current implemented features
- Cookie authentication and role claims.
- Administrator-only student and course create/edit/delete.
- Administrator and Teacher student listing/details.
- Authenticated course catalogue.
- Student search.
- CSV persistence and initial demo records.
- Server-side validation of key business rules.
- Anti-forgery validation on POST actions.
- Responsive Bootstrap layout.

## Important limitations / next steps
This is a functional starter implementation, not a production-ready school information system. Before production use:
1. Add record-level authorization for teacher assignments and student self-service.
2. Add complete student self-service and mark-entry workflows.
3. Add teacher and account administration screens.
4. Improve CSV parsing to support multiline quoted records and add robust locking across processes.
5. Add automated xUnit unit/integration/security tests.
6. Add audit log, reporting, backups, rate limiting, and deployment hardening.
7. Use HTTPS and securely provision credentials.

## Architecture
- `SIMS.Web` concerns are currently grouped in the single project for ease of running.
- `Models` contains domain data models.
- `Services` contains business logic and CSV persistence. Student rules use `IStudentService`, `IStudentRepository` and `IStudentAccountSynchronizer`; the CSV adapters are registered through dependency injection.
- `Controllers` handle HTTP requests and authorization.
- `Views` contain Razor UI.
- `SIMS.Tests` contains xUnit unit tests with in-memory test doubles for the student service collaborators.

For a higher-grade submission, split the project into Domain, Application, Infrastructure, Web, and Tests projects and include UML diagrams that match the actual code.
