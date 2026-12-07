using CommunityToolkit.Mvvm.ComponentModel;
using FinanceTracker.Services;
using System.Collections.ObjectModel;
using System.Globalization;

namespace FinanceTracker.ViewModels;

public partial class ProjectsViewModel(
    ProjectService projectService) : ObservableObject
{
    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    public ObservableCollection<ProjectRow> Projects { get; } = [];

    public async Task LoadAsync()
    {
        if (IsBusy)
            return;

        try
        {
            IsBusy = true;
            ErrorMessage = string.Empty;

            var projects = await projectService.GetProjectsAsync();

            Projects.Clear();

            foreach (var project in projects)
                Projects.Add(ProjectRow.From(project));
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Unable to load projects: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task<Guid?> CreateAsync(string name) =>
        RunAsync(() => projectService.CreateProjectAsync(name));

    public Task RenameAsync(Guid id, string name) =>
        RunAsync(async () =>
        {
            await projectService.RenameProjectAsync(id, name);
            return Guid.Empty;
        });

    public Task DeleteAsync(Guid id) =>
        RunAsync(async () =>
        {
            await projectService.DeleteProjectAsync(id);
            return Guid.Empty;
        });

    private async Task<Guid?> RunAsync(Func<Task<Guid>> action)
    {
        try
        {
            ErrorMessage = string.Empty;
            var result = await action();
            await LoadAsync();
            return result;
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            return null;
        }
    }

    internal static string FormatMoney(long amount) =>
        $"UGX {amount.ToString("N0", CultureInfo.InvariantCulture)}";
}

public sealed record ProjectRow(
    Guid Id,
    string Name,
    string EstimatedText,
    string SpentText,
    string ProgressText,
    double Progress)
{
    public static ProjectRow From(ProjectSummary p) => new(
        p.Id,
        p.Name,
        $"Estimated {ProjectsViewModel.FormatMoney(p.Estimated)}",
        $"Spent {ProjectsViewModel.FormatMoney(p.Spent)}",
        p.ItemCount == 0
            ? "No items yet"
            : $"{p.BoughtCount} of {p.ItemCount} items bought",
        p.ItemCount == 0 ? 0 : (double)p.BoughtCount / p.ItemCount);
}
