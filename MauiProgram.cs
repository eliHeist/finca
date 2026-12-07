using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;

using CommunityToolkit.Maui;

using FinanceTracker.Data;
using FinanceTracker.Services;
using FinanceTracker.Pages;
using FinanceTracker.ViewModels;

namespace FinanceTracker;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.UseMauiCommunityToolkit()
			// Long-press the app icon: Add expense / Add income (see App.OpenQuickAction).
			.ConfigureEssentials(essentials => essentials
				.AddAppAction(App.QuickAddExpense, "Add expense")
				.AddAppAction(App.QuickAddIncome, "Add income")
				.OnAppAction(action => (Application.Current as App)?.OpenQuickAction(action.Id)))
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
				fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
			});

#if DEBUG
		builder.Logging.AddDebug();
#endif

        var databasePath = Path.Combine(
            FileSystem.AppDataDirectory,
            "ft.db"
        );

        builder.Services.AddDbContextFactory<FinanceDbContext>(
            options => options.UseSqlite(
                $"Data Source={databasePath}"
            )
        );

        builder.Services.AddSingleton<DatabaseInitializer>();
        builder.Services.AddSingleton<DefaultDataSeeder>();
        builder.Services.AddSingleton<AppLockService>();
        builder.Services.AddTransient<AccountService>();
        builder.Services.AddTransient<AccountsViewModel>();
        builder.Services.AddTransient<AccountsPage>();
        builder.Services.AddTransient<TransactionService>();
        builder.Services.AddTransient<ExpenseViewModel>();
        builder.Services.AddTransient<ExpensePage>();
        builder.Services.AddTransient<IncomeViewModel>();
        builder.Services.AddTransient<IncomePage>();
        builder.Services.AddTransient<ReportService>();
        builder.Services.AddTransient<ReportPdfService>();
        builder.Services.AddTransient<ReportsViewModel>();
        builder.Services.AddTransient<ReportsPage>();
        builder.Services.AddTransient<DashboardService>();
        builder.Services.AddTransient<HomeViewModel>();
        builder.Services.AddTransient<HomePage>();
        builder.Services.AddTransient<TransactionsViewModel>();
        builder.Services.AddTransient<TransactionsPage>();
        builder.Services.AddTransient<OrganizationService>();
        builder.Services.AddTransient<OrganizationsViewModel>();
        builder.Services.AddTransient<OrganizationsPage>();
        builder.Services.AddTransient<CategoryService>();
        builder.Services.AddTransient<CategoriesViewModel>();
        builder.Services.AddTransient<CategoriesPage>();
        builder.Services.AddTransient<ProjectService>();
        builder.Services.AddTransient<ProjectsViewModel>();
        builder.Services.AddTransient<ProjectsPage>();
        builder.Services.AddTransient<ProjectDetailViewModel>();
        builder.Services.AddTransient<ProjectDetailPage>();
        builder.Services.AddTransient<PurchaseItemViewModel>();
        builder.Services.AddTransient<PurchaseItemPage>();
        builder.Services.AddTransient<PaymentMethodService>();
        builder.Services.AddTransient<PaymentMethodsViewModel>();
        builder.Services.AddTransient<PaymentMethodsPage>();
        builder.Services.AddTransient<RecurringService>();
        builder.Services.AddTransient<RecurringViewModel>();
        builder.Services.AddTransient<RecurringPage>();
        builder.Services.AddTransient<AllowanceService>();
        builder.Services.AddTransient<AllowancesViewModel>();
        builder.Services.AddTransient<AllowancesPage>();
        builder.Services.AddTransient<ReceiptService>();
        builder.Services.AddTransient<BackupService>();
        builder.Services.AddTransient<RestoreService>();
        builder.Services.AddTransient<DriveBackupService>();
        builder.Services.AddTransient<SettingsPage>();

        return builder.Build();
	}
}
