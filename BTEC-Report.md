# SIMS Application Testing and SOLID Design Report

**Unit:** BTEC Unit 20 – Software Testing  
**System:** Student Information Management System (SIMS)  
**Implementation:** ASP.NET Core MVC, .NET 8 and xUnit.net  

## Introduction

This report evaluates the testing approach for a Student Information Management System (SIMS). The application allows authorised staff to find and maintain student records. Student records are stored in CSV files, while the ASP.NET Core MVC application uses dependency injection (DI) to connect controllers to application services. The report compares unit, integration and end-to-end (E2E) testing; evaluates developer-produced and vendor-provided testing tools; explains the refactoring of student management around SOLID principles; and assesses the strengths and limitations of unit testing.

## Activity 1 – Testing approaches and tools

### 1.1 Unit, integration and end-to-end testing

Testing levels differ mainly in scope, speed, isolation and the kinds of defects they reveal. The boundaries are practical rather than absolute: teams may define integration tests differently, so the important point is to document what each test includes (Fowler, 2018).

| Criterion | Unit testing | Integration testing | End-to-end (E2E) testing |
|---|---|---|---|
| Purpose | Check one method or small class in isolation, such as student validation and duplicate checks. | Check that connected components work together, such as `StudentService`, the CSV repository and dependency injection. | Check a complete user journey through the running application, such as an administrator logging in and creating a student. |
| Scope | Narrow; external collaborators are usually replaced with fakes, stubs or mocks. | Wider; two or more components are exercised together. It may include a real filesystem, database or web host. | Broad; UI, routing, authentication, application logic and persistence are exercised together. |
| Typical defects found | Incorrect conditions, input handling, normalisation and business rules. | Incorrect contracts, DI configuration, serialization, persistence behaviour or component interaction. | Broken navigation, authentication, browser behaviour, UI validation and failures across multiple layers. |
| Speed and feedback | Usually fastest; failures tend to point to a small area of code. | Slower than an isolated unit test because real components or infrastructure may be started. | Usually slowest because the application and browser or UI automation must run. |
| Test data and setup | Small in-memory objects and test doubles; usually no external state. | Requires a controlled database, temporary files or a test server and cleanup. | Requires a running application, known accounts and carefully controlled state. |
| Main limitation | Does not prove that the real repository, web host, UI or production configuration works. | May be more expensive to maintain and can fail because of infrastructure or environment issues. | Failures can be difficult to diagnose; tests are sensitive to UI changes and take longer to run. |
| Example in SIMS | Verify that duplicate student numbers are rejected and the repository is not changed. | Verify that the registered `CsvStudentRepository` reads and writes the expected student data. | Sign in as the administrator, add a student through the Students page, then confirm it appears in the directory. |

Microsoft describes unit tests as checking an individual unit of work, while integration tests exercise two or more components together and often include infrastructure concerns (Microsoft, n.d.-a). Fowler recommends a test portfolio with many fast, narrow tests and fewer broad tests, because broad tests provide different confidence but are slower and harder to diagnose (Fowler, 2018). For this SIMS submission, the supplied automated suite is a set of unit tests. It does not claim to be an integration or E2E suite.

### 1.2 Developer-produced and vendor-provided tools

For this comparison, **developer-produced tools** means tools or test code created and maintained by the project team or an open-source developer community. **Vendor-provided tools** means products and platforms supplied and supported by a software vendor. The distinction concerns ownership and support, not whether a tool is capable of testing. Open-source software may still be developed by a vendor, and commercial tools can be extended by developers.

| Tool category and example | How it can be used for SIMS | Benefits | Limitations and costs |
|---|---|---|---|
| Developer-produced: project-written test cases and fakes | The xUnit tests provide a small in-memory `IStudentRepository` and account synchronizer to exercise service rules without CSV files. | Tests target the school's own rules; developers control test data and can run the suite locally or in CI. Fakes avoid file-system cleanup and make validation tests repeatable. | The team must design, review and maintain the test code. A fake can diverge from the real CSV repository, so it cannot replace integration tests. |
| Developer/community-produced: xUnit.net | xUnit attributes and assertions define the SIMS tests. The xUnit runner adapter connects the framework to Visual Studio Test Explorer and `dotnet test` (xUnit.net, n.d.). | Open-source, extensible, familiar C# syntax and supported in the .NET test ecosystem. It can be used without buying an additional test framework. | It tests only the behaviour that developers choose to encode. The framework itself does not prove the UI or production configuration works. Version compatibility and package maintenance still need attention. |
| Vendor-provided: Microsoft .NET SDK CLI and test platform | `dotnet test` builds and runs the solution's tests and can be used in local scripts or CI. | Repeatable command-line feedback; it integrates with the .NET build process and is suitable for automation. | A successful test command only reports on discovered tests; missing or poorly designed tests can leave important paths untested. SDK and runner versions must be maintained. |
| Vendor-provided: Microsoft Visual Studio Test Explorer | Developers can discover, run and inspect the xUnit results through a graphical interface. | Convenient for a classroom demonstration and for inspecting individual passed or failed tests; Microsoft documents Test Explorer as a way to run tests and view results (Microsoft, n.d.-b). | It requires a compatible Visual Studio installation and test adapter. IDE results should be reproducible from the command line rather than depending on one developer's machine. |

The chosen combination is xUnit.net for test definitions, Microsoft Test SDK and the Visual Studio runner adapter for discovery, and Visual Studio Test Explorer or `dotnet test` to execute them. This gives the assignment a developer-maintained behaviour suite and vendor-supported execution interfaces. Neither category removes the need for good test design.

### 1.3 Proposed test strategy for SIMS

The immediate priority is fast unit coverage for student rules: required fields, email shape, unique student number, unique email, case-insensitive lookup, search, normalization, updates and deletion coordination. These tests should remain deterministic and independent of CSV files.

The next layer should add integration tests for `CsvStudentRepository` using a temporary content directory, and a test host that confirms DI resolves the production student service. These would catch CSV mapping and registration defects not covered by the current fake-based suite. A small number of browser-driven E2E tests should cover the administrator journey and authorization boundaries. This layered approach places checks near the source of a defect and reserves slower broad tests for behaviours that cannot be established below that level (Fowler, 2018).

## Activity 2 – SOLID refactoring in the SIMS student feature

The SOLID discussion below applies the object-oriented design principles described by Martin (2000) to the current student-management code.

### 2.1 Before refactoring

The original student service depended directly on `CsvStore`:

```csharp
public sealed class StudentService(CsvStore store) : IStudentService
{
    public async Task<List<Student>> GetAllAsync(string? search = null)
    {
        var items = await store.GetStudentsAsync();
        // Search and sort student records...
    }

    public async Task<(bool Ok, string Error)> SaveAsync(Student student, string? initialPassword = null)
    {
        // Normalize and validate student data...
        var items = await store.GetStudentsAsync();
        await store.SaveStudentsAsync(items);
        // Read and update user accounts, including password hashes...
    }
}
```

This design had useful encapsulation at the service interface, but the implementation still knew the concrete CSV storage class. The service combined student search and validation, persistence, account synchronization and password hashing. As a result, testing business rules required the concrete storage implementation or filesystem setup, and changing storage could affect business logic. The direct `CsvStore` dependency also made it harder to substitute persistence in a focused unit test.

### 2.2 After refactoring

The application now defines a persistence boundary and a separate account-synchronization boundary. The application service depends on those abstractions:

```csharp
public interface IStudentRepository
{
    Task<List<Student>> GetAllAsync();
    Task SaveAllAsync(IEnumerable<Student> students);
    Task DeleteAsync(string id);
}

public interface IStudentAccountSynchronizer
{
    Task SynchronizeAsync(Student student, string previousStudentNumber,
        string previousEmail, string? initialPassword);
    Task DeleteAsync(Student student);
}

public sealed class StudentService(
    IStudentRepository repository,
    IStudentAccountSynchronizer accountSynchronizer) : IStudentService
{
    // Search, validation, duplicate checks and orchestration live here.
}
```

The production adapters `CsvStudentRepository` and `CsvStudentAccountSynchronizer` use `CsvStore`. The DI container binds the interfaces to those implementations in `Program.cs`:

```csharp
builder.Services.AddScoped<IStudentRepository, CsvStudentRepository>();
builder.Services.AddScoped<IStudentAccountSynchronizer, CsvStudentAccountSynchronizer>();
builder.Services.AddScoped<IStudentService, StudentService>();
```

The xUnit test project supplies in-memory implementations of the two interfaces. For example, a duplicate-number test verifies that the operation fails, existing data is retained and account synchronization is not called. This checks visible behaviour without depending on CSV parsing or a password hasher.

### 2.3 Applying SOLID principles

| Principle | Application to this SIMS feature |
|---|---|
| Single Responsibility (SRP) | `StudentService` handles application rules and orchestration; `CsvStudentRepository` handles student persistence and related student references; `CsvStudentAccountSynchronizer` handles login-account synchronization. Each class has a more focused reason to change. |
| Open/Closed (OCP) | A different `IStudentRepository` implementation can be added for a database without rewriting student validation and search rules. New behaviour still needs deliberate design; the interface does not make every change automatically closed to modification. |
| Liskov Substitution (LSP) | Any `IStudentRepository` implementation should honour the same read, save and delete expectations. The in-memory fake used by tests and the CSV adapter are substitutes at the application boundary. Their behaviour must remain compatible. |
| Interface Segregation (ISP) | The student repository exposes only student persistence operations rather than making `StudentService` depend on the broad `CsvStore` API for users, courses, marks and schedules. Account synchronization has its own small interface. |
| Dependency Inversion (DIP) | The high-level `StudentService` depends on `IStudentRepository` and `IStudentAccountSynchronizer`, not on `CsvStore`. The DI composition root supplies the concrete CSV implementations. |

The refactoring improves testability and isolates change, while introducing extra interfaces and classes that must be maintained. The repository is still backed by CSV, so this change does not add transactions, cross-process locking or relational integrity. The student save and account synchronization are two operations; a failure between them can leave them temporarily inconsistent. These limitations should be addressed if the application moves beyond a classroom demonstration.

## Activity 3 – Evaluation of unit testing

### 3.1 Benefits

**Fast, focused feedback.** The student tests run against in-memory collaborators instead of booting the MVC app or reading CSV files. A failure in duplicate checking or normalization is easier to locate than a failure observed only after a complete browser journey. Microsoft identifies reduced time spent on manual functional checks and regression support as benefits of unit tests (Microsoft, n.d.-c).

**Regression protection.** Tests preserve expected behaviour for duplicate identifiers, case-insensitive identity lookup and validation. When student-service code changes, the suite can reveal an unintended change before the feature is demonstrated or released.

**Executable examples.** Each test shows a concrete input and expected result. This can help a future developer understand the rules. That benefit depends on meaningful names and assertions; opaque tests can mislead rather than document.

**Design feedback.** A service that can be exercised through small interfaces is easier to test without filesystem setup. Microsoft notes that unit testing can encourage simpler, readable and efficient code when tests are used as design feedback (Microsoft, n.d.-a). Here, extracting repository and account synchronization boundaries makes the main student rules independently testable.

### 3.2 Limitations and risks

**Limited system confidence.** Passing service unit tests does not prove that the CSV adapter writes valid rows, that dependency injection is configured correctly, that MVC authorization is secure, or that a browser flow works. Those behaviours need integration and E2E coverage.

**Test doubles can be inaccurate.** The in-memory fake deliberately implements only the contract needed by the service tests. It does not mimic CSV quoting, persistence across restarts, file locking, or malformed files. Tests could pass while production persistence fails.

**Maintenance cost and brittleness.** Tests take time to write and update. Tests that assert implementation details rather than observable outcomes can break during safe refactoring and discourage useful design changes. Fowler recommends testing behaviour and avoiding unnecessary duplication across test levels (Fowler, 2018).

**False confidence from coverage numbers.** A high percentage of executed lines does not show that assertions are meaningful or that all important outcomes have been checked. The SIMS tests focus on representative student-service outcomes; they are not proof of complete functional, security or performance coverage.

**The code may still have untested failure cases.** The present suite does not exercise filesystem failure, concurrent updates, invalid CSV, authentication, role checks, or failures between saving the student and synchronizing the account. These are appropriate targets for later integration, security and E2E tests.

### 3.3 Overall judgement

Unit testing is valuable for the deterministic rules in student management and should form the largest, fastest layer of this feature's automated checks. The new interfaces make that layer practical. However, the CSV-backed repository, MVC authorization and complete user journey remain outside the supplied unit suite. For a stronger assurance case, retain these focused unit tests and add a smaller integration suite for persistence and DI plus a few E2E tests for critical user journeys. The different layers answer different questions and should be reported separately.

## Running the application and capturing evidence

1. Open `BTEC.sln` in Visual Studio 2022 and allow NuGet restore to complete.
2. Set `SIMS` as the startup project and run the application. Sign in with the local demo administrator account shown in `SIMS/README.md`, open **Students**, and capture the directory or student-details page after the feature is displayed.
3. Open **Test > Test Explorer**, choose **Run All**, wait for completion, and capture the Test Explorer with the passed/failed totals and the `SIMS.Tests` test list visible.
4. Save the two screenshots as separate image files for the assignment submission. The screenshots are evidence from the local Visual Studio session and should not be recreated from sample or edited test output.

The command-line equivalent for the tests is:

```powershell
dotnet test BTEC.sln --configuration Release
```

## References

Fowler, M. (2018) ‘The Practical Test Pyramid’. Available at: https://martinfowler.com/articles/practical-test-pyramid.html (Accessed: 6 December 2026).

Microsoft (n.d.-a) ‘Testing in .NET’. Microsoft Learn. Available at: https://learn.microsoft.com/en-us/dotnet/core/testing/ (Accessed: 6 December 2026).

Microsoft (n.d.-b) ‘Unit test basics with Test Explorer’. Microsoft Learn. Available at: https://learn.microsoft.com/en-us/visualstudio/test/unit-test-basics (Accessed: 6 December 2026).

Microsoft (n.d.-c) ‘Best practices for writing unit tests’. Microsoft Learn. Available at: https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-best-practices (Accessed: 6 December 2026).

Martin, R.C. (2000) ‘Design Principles and Design Patterns’. Object Mentor. Available at: https://wnmurphy.com/assets/pdf/Robert_C._Martin_-_2000_-_Principles_and_Patterns.pdf (Accessed: 6 December 2026).

xUnit.net (n.d.) ‘Getting Started with xUnit.net v2’. Available at: https://xunit.net/docs/getting-started/v2/getting-started (Accessed: 6 December 2026).
