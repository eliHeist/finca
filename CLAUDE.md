# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

**Arupiya** (project/namespace `FinanceTracker`) — an offline-first Android personal finance tracker built with .NET MAUI (net10.0, Android-only target, minimum Android 7.0 / API 24 because Google Play Services needs it), EF Core + SQLite, CommunityToolkit.Mvvm and CommunityToolkit.Maui. Currency is UGX, stored as whole shillings in `long` fields (never decimals).

`screens.md` is the functional spec for every screen and the financial domain rules (section 12). Read it before changing financial logic or redesigning a screen.

## Commands

Tests: `tests/FinanceTracker.Tests` (xunit, plain net10.0) links `Models/`, `Data/` and `Services/` (minus the MAUI-only Backup/Restore/Theme services) and runs them against temp SQLite files, so it needs no Android build. Run it after changing financial logic or adding a `SchemaUpgrader` step:

```powershell
dotnet test tests/FinanceTracker.Tests
```

The app csproj excludes `tests/**`. There is no linter. App builds are slow, so build only when needed (not after every change), and always with the beta identity — the beta app is the one in daily use:

```powershell
dotnet build -f net10.0-android -p:ApplicationId=com.dakdot.arupiya.beta "-p:ApplicationTitle=Arupiya Beta"
```

Release APKs (from README):

```powershell
# beta (installs side-by-side with production)
dotnet publish -f net10.0-android -c Release -p:AndroidPackageFormat=apk -p:AndroidFastDeploymentEnabled=false -p:RuntimeIdentifiers=android-arm64 -p:ApplicationID=com.dakdot.arupiya.beta "-p:ApplicationTitle=Arupiya Beta"
# production
dotnet publish -f net10.0-android -c Release -p:AndroidPackageFormat=apk -p:AndroidFastDeploymentEnabled=false -p:ApplicationID=com.dakdot.arupiya -p:ApplicationTitle="Arupiya"
```

App id, title, display version and icon live in `AppIdentity.props` (imported by the csproj). Bump `ApplicationDisplayVersion` there for releases. A `beta` branch exists for pre-release work and is merged into `main`.

## Architecture

**Layering:** `Pages/` (XAML + thin code-behind, navigation and dialogs only) → `ViewModels/` (`ObservableObject` with `[ObservableProperty]`/`[RelayCommand]`, formatting, form validation) → `Services/` (all DB access and financial rules) → `Data/FinanceDbContext`. Everything is registered in `MauiProgram.cs`; pages and view models are transient and resolved by Shell via DI, so any new page/VM/service must be registered there. Services take `IDbContextFactory<FinanceDbContext>` and create a short-lived context per call.

**Startup:** `App.CreateWindow` shows a loading page, runs `DatabaseInitializer` (`EnsureCreatedAsync` + creates the Personal/External accounts and a default organization on first run) and `DefaultDataSeeder` (default categories), then swaps in `AppShell`. The DB file is `ft.db` in `FileSystem.AppDataDirectory`.

**Schema changes:** there are no EF migrations — the schema comes from `EnsureCreated`, which does nothing on an existing database. Any model change that alters tables/columns (or needs a data fix) must also get a new numbered raw-SQL step appended to `Data/SchemaUpgrader.cs`. `DatabaseInitializer` stamps a new DB with the latest version and runs pending steps on an existing DB, tracking progress in SQLite `PRAGMA user_version`. Never edit or reorder a shipped step. Make steps re-runnable (`IF NOT EXISTS`; `ALTER TABLE "T" ADD COLUMN "C"` with quoted names, which the runner skips if the column exists), and add the step's reverse to `BackToVersion…` in `SchemaUpgradeTests` so the parity test checks an upgraded DB equals a new one.

**Navigation:** `AppShell.xaml` has a 4-tab `TabBar` (Home, Projects, Reports, Settings). Other pages (Income, Expense, Transactions, Accounts, Organizations, Categories, PaymentMethods, Recurring, ProjectDetail, PurchaseItem) are pushed routes registered in `AppShell.xaml.cs` and reached via `Shell.Current.GoToAsync(nameof(XPage))`; Settings links to the management pages. Pages reload data in `OnAppearing`.

**Domain model (the non-obvious part):**
- Exactly two accounts: `AccountType.Personal` and `AccountType.External`. Services look them up by type + `IsActive`, not by id.
- An externally funded expense is written as **two linked rows** in one DB transaction (`TransactionService.RecordExpenseAsync`): an Expense from the External account with `OrganizationId`, plus an Income row with `IsExternalFundingOffset = true`, linked both ways via `RelatedTransactionId`. Deleting the expense must delete its offset atomically; offsets are never shown or deleted directly.
- Every query computing totals or listing transactions must filter `IsPosted` and exclude `IsExternalFundingOffset` from income. `ReportService` is the single source of truth for summary figures (genuine income, personal/external expenses, total funds, personal net, per-organization and per-category breakdowns); `GetMonthlyTrendAsync` (Reports chart, PDF) is built from `GetReportAsync` per month, and `ReportPdfService` (Android `PdfDocument`) exports the report on screen; `HomeViewModel` reuses it for the current month. `DashboardService` provides transaction lists for Home and Transactions.
- Report date ranges are start-inclusive, end-exclusive (`endDate.Date.AddDays(1)`) on `OccurredAt`.
- Categories, organizations, accounts and payment methods are deactivated (`IsActive`), never hard-deleted. New-entry forms show only active items; reports include inactive ones.
- Transactions are corrected by delete + re-enter. Duplicate (Transactions page) opens the Income/Expense form with `?copyOf=<id>`, pre-filled from `TransactionService.GetTemplateAsync`, dated today. `UpdateExpenseAsync`/`UpdateIncomeAsync` exist in `TransactionService` but are not wired to any UI — don't add editing unless asked.
- Allowances (`AllowanceService`, Allowances page): `AllowancePolicy` holds an organisation's daily rate over a date range (a new rate ends the old one the day before). Days/amounts owed are posted `TransactionKind.Allowance` rows with `OrganizationId`: a claim, never in income/expense/account totals. A payment ("settlement") is a normal genuine Income to Personal with `OrganizationId` set. Outstanding = Allowance sum − non-offset Income sum per organisation. Transfer/Settlement/Adjustment kinds and `LedgerEntry` remain unused.

**Payment methods, budgets, recurring:**
- `PaymentMethod` (Cash, Mobile Money, Bank seeded once) is an optional label on a transaction (`PaymentMethodId`), not an account: it holds no balance. The forms remember the last one used (Preferences).
- `Category.MonthlyBudget` (expense categories only). `ReportService.GetBudgetsAsync` counts personal-account spending in the month so far; externally funded spending does not use up a budget. Shown on Home.
- `RecurringEntry` (weekly/monthly) is created from the forms' Repeat picker after saving. Nothing is auto-recorded: Home lists due entries, and Record (amount confirmable) / Skip move `NextDueDate` on. Monthly dates count from `StartDate` so they don't drift. `IncomeViewModel`/`ExpenseViewModel` share `EntryFormViewModel`.
- `DashboardService.GetTransactionsAsync(TransactionFilter)` does search (title, category, source, method, amount), type, date range and method filtering.

**Quick add and receipts:** App-icon shortcuts (Add expense/income) are MAUI `AppActions` registered in `MauiProgram`; `MainActivity` forwards the intent, and `App.OpenQuickAction` waits until the Shell is up and unlocked. Receipt photos are files `AppData/receipts/<transactionId:N>.jpg` (`ReceiptService`, no schema change; in Drive backups, not in .db/JSON/CSV exports); deleting the transaction deletes its photo and `PruneAsync` at start-up removes orphans.

**App lock:** `AppLockService` (singleton) keeps a salted PBKDF2 PIN hash (`PinHasher`) in SecureStorage and on/off flags in Preferences. `App` shows `LockPage` at start and as a modal over the Shell after 30 s in the background; if the hash is unreadable (e.g. restored to a new phone) the lock switches itself off rather than locking the user out. Fingerprint uses the framework `BiometricPrompt` (Android 9+, `Platforms/Android/BiometricUnlock.cs`), no AndroidX package.

**Projects (shopping plans):** `Project` > `ProjectGroup` > `ProjectItem` (estimate) > `ProjectItemCharge` (named extra costs, added when bought), all in `Models/Project.cs`, managed by `ProjectService`. Buying an item records ONE normal Expense (price + all charges) through `TransactionService.AddExpenseAsync` in the same DB transaction, stored on `ProjectItem.ExpenseTransactionId`. `TransactionService.DeleteTransactionAsync` calls `ProjectService.ResetPurchasesForExpenseAsync`, so deleting that expense anywhere (or Undo purchase) marks the item not bought. Deleting projects/groups/items removes planning data only; recorded expenses stay. `ProjectItem.EstimatedAmount` is the total (quantity × unit estimate), so sums never multiply; `IsMustHave` items sort first. `Project.SavedAmount` is a note of money set aside (not a transaction) and `TargetDate` drives `ProjectService.PlanSavings`; groups can be shared as a text checklist (`BuildShoppingList`).

**Theming (light/dark):** page colors (`PageBackground`, `Surface`, `SurfaceAlt`, `Border`, `TextPrimary`, `TextMuted`, `Accent`, `Success`, `Warning`, `Error`, `ErrorBg`, `AccentTint`/`SuccessTint`/`WarningTint`, `LogoBackdrop`) are defined in both `Resources/Styles/LightTheme.xaml` and `DarkTheme.xaml` with the same keys, drawn from the logo (orange `#FA430E`, navy `#14202D`/`#1E2C40`, blue-grey `#DAE3F0`). Always use them via `{DynamicResource ...}` (or `SetDynamicResource` in code), never `StaticResource` or hex literals, or they won't switch. `ThemeService` swaps the dictionary on `App.Resources.MergedDictionaries` and stores the System/Light/Dark choice (Settings > Appearance) in Preferences. `Colors.xaml` holds only theme-independent colors used by the template styles in `Styles.xaml`. Icons are Lucide SVGs (24px, stroke-based; see `THIRD_PARTY_NOTICES.md`) under `Resources/Images/icons/`, always referenced as `icons/<name>.png`. Their stroke colors are fixed, so inline icons use colors visible on both themes (orange `#FA430E`, green `#2BC487`, yellow `#F5B942`, muted `#8A9AB0`, white only on accent buttons); tab-bar icons (`#F5F3F0`) are tinted by Shell. Replace `currentColor` with a real color when adding a Lucide icon. Reusable action sheets use `Pages/OptionsPopup` (CommunityToolkit `Popup<string>` returning the chosen option key). Money is displayed with `Money.Format(amount)` (`Services/Money.cs`, "UGX 1,234" in invariant culture).

**Google Drive backup:** `DriveBackupService` uploads a zip (`arupiya.db` from `VACUUM INTO` + `receipts/*.jpg`) to the Drive `appDataFolder` over the REST API, keeps the newest 5, and restores through `RestoreService` (same checks, upgrade and safety copy as importing a .db). The token comes from Play Services `AuthorizationClient` (`Platforms/Android/GoogleDriveAuth.cs`, scope `drive.appdata` only; consent result arrives in `MainActivity.OnActivityResult`). No client id is in the app: Google matches the package name + signing-key SHA-1 against the Android OAuth clients in the "Arupiya" Cloud project, so Drive only works in APKs signed with the release key (not debug builds). The weekly backup runs silently from `App` start-up when enabled in Settings. The extra `Xamarin.AndroidX.*` package references in the csproj only lift versions pulled in by `Xamarin.GooglePlayServices.Auth` to match MAUI's.

**Releases:** `.github/workflows/release.yml` builds and signs an APK on `v*` tags (`-beta` tags → beta id, pre-release) using the `ARUPIYA_*` repository secrets, and attaches it to a GitHub Release. versionCode is 100 + the run number.
