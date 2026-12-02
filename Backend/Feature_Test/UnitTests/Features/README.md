# Use-case domain tests (UC-01–UC-17)

Each folder holds the **domain-layer** scenarios for one use case. The tests only exercise `Domain/`
(aggregates, entities, value objects and domain services) through its public API — no database, HTTP or
application handlers. Integration tests live in `WebApiTests`, split the same way by use case:

- `WebApiTests/HandlerTests/UCxx_*` — Application handlers with fake repositories
- `WebApiTests/RepositoryTests/UCxx_*` — Persistence repositories and queries against SQLite
- `WebApiTests/WebTests/UCxx_*` — HTTP endpoints and WebApi authorization
- `CrossCutting/` (in every layer) — tests that are not tied to one use case

Shared builders live in [DomainTestData.cs](DomainTestData.cs).

| Use case | Folder | Domain under test |
| --- | --- | --- |
| UC-01 Register time on accessible work (#48) | [UC01_RegisterTimeOnAccessibleWork](UC01_RegisterTimeOnAccessibleWork) | `TimeRegistrationDomainService`, `TimeEntry.Record`, `Duration`, `RegistrationPeriodMode` |
| UC-02 Inspect the category review queue (#49) | [UC02_InspectCategoryReviewQueue](UC02_InspectCategoryReviewQueue) | `Employee.CanReviewTimeEntries`, `CatagoryReviewer` |
| UC-03 Approve or reject a submitted entry (#50) | [UC03_ApproveOrRejectSubmittedEntry](UC03_ApproveOrRejectSubmittedEntry) | `TimeEntryReviewDomainService`, `TimeEntry.Approve/Reject`, `RejectionReason` |
| UC-04 Review weekly entries and totals (#51) | [UC04_ReviewWeeklyEntriesAndTotals](UC04_ReviewWeeklyEntriesAndTotals) | `WorkDatePeriod`, current-version projections on `TimeEntry` |
| UC-05 Manage accounts and explicit access (#52) | [UC05_ManageAccountsAndExplicitAccess](UC05_ManageAccountsAndExplicitAccess) | `Employee`, `DepartmentStaffingDomainService` |
| UC-06 Sign in locally (#53) | [UC06_SignInLocally](UC06_SignInLocally) | Employee status and `Employee` grant used by login |
| UC-07 Create an approved-time export (#54) | [UC07_CreateApprovedTimeExport](UC07_CreateApprovedTimeExport) | `Export`, `ExportClosureDomainService` |
| UC-08 Create work under a permitted category (#55) | [UC08_CreateWorkUnderPermittedCategory](UC08_CreateWorkUnderPermittedCategory) | `WorkPlanningDomainService`, `Department`, `Task` |
| UC-09 Find selectable and assigned work (#56) | [UC09_FindSelectableAndAssignedWork](UC09_FindSelectableAndAssignedWork) | `WorkSelectionRules` |
| UC-10 Correct an editable time entry (#57) | [UC10_CorrectEditableTimeEntry](UC10_CorrectEditableTimeEntry) | `TimeEntry.Change/Delete` |
| UC-11 See the top-ten hours distribution (#58) | [UC11_SeeTopTenHoursDistribution](UC11_SeeTopTenHoursDistribution) | `Employee.CanViewTimeReports` (ranking is a persistence query) |
| UC-12 Understand a rejected entry (#59) | [UC12_UnderstandRejectedEntry](UC12_UnderstandRejectedEntry) | `TimeEntry.CurrentRejectionReason`, `TimeEntry.Resubmit` |
| UC-13 Install the mobile app (#60) | [UC13_InstallMobileApp](UC13_InstallMobileApp) | None — frontend only |
| UC-14 Queue and synchronize offline time (#99) | [UC14_QueueAndSynchronizeOfflineTime](UC14_QueueAndSynchronizeOfflineTime) | Domain rules applied when queued entries are synced |
| UC-15 Organize categories and visibility (#62) | [UC15_OrganizeCategoriesAndVisibility](UC15_OrganizeCategoriesAndVisibility) | `Department` subcategories, visibility, charged-department transfer |
| UC-16 Route review by category (#63) | [UC16_RouteReviewByCategory](UC16_RouteReviewByCategory) | `CatagoryReviewer` + review scope in `TimeEntryReviewDomainService` |
| UC-17 Delegate work with individual plans (#64) | [UC17_DelegateWorkWithIndividualPlans](UC17_DelegateWorkWithIndividualPlans) | `TaskAssignment`, `PlannedDuration`, `TargetCompletionDate` |
| Cross-cutting | [CrossCutting](CrossCutting) | Value objects and domain encapsulation |

Run only these tests:

```bash
dotnet test Backend/Feature_Test/Feature_Test.csproj --filter "FullyQualifiedName~Feature_Test.UnitTests.Features"
```
