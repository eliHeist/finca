using FinanceTracker.ViewModels;

using CommunityToolkit.Maui.Extensions;

namespace FinanceTracker.Pages;

public partial class ProjectsPage : ContentPage
{
    private readonly ProjectsViewModel _viewModel;

    public ProjectsPage(ProjectsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadAsync();
    }

    private async void OnAddClicked(object? sender, EventArgs e)
    {
        var name = await DisplayPromptAsync(
            "New project",
            "What are you planning for? e.g. Living alone",
            maxLength: 100);

        if (string.IsNullOrWhiteSpace(name))
            return;

        var id = await _viewModel.CreateAsync(name);

        if (id is Guid projectId)
            await OpenProjectAsync(projectId);
    }

    private async void OnProjectTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is ProjectRow project)
            await OpenProjectAsync(project.Id);
    }

    private async void OnOptionsClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: ProjectRow project })
            return;

        var popup = new OptionsPopup(
            "Project options",
            new[]
            {
                new PopupOption("rename", "Rename project"),
                new PopupOption(
                    "delete",
                    "Delete project",
                    IsDestructive: true)
            });

        var result = await this.ShowPopupAsync<string>(popup);

        switch (result.Result)
        {
            case "rename":
                var name = await DisplayPromptAsync(
                    "Rename project",
                    "Enter the new project name:",
                    initialValue: project.Name,
                    maxLength: 100);

                if (name is not null)
                    await _viewModel.RenameAsync(project.Id, name);
                break;

            case "delete":
                var confirmed = await DisplayAlertAsync(
                    "Delete project",
                    $"Delete '{project.Name}' with all its groups and items? " +
                    "Expenses already recorded for bought items stay in your transactions.",
                    "Delete",
                    "Cancel");

                if (confirmed)
                    await _viewModel.DeleteAsync(project.Id);
                break;
        }
    }

    private static Task OpenProjectAsync(Guid projectId) =>
        Shell.Current.GoToAsync(
            nameof(ProjectDetailPage),
            new Dictionary<string, object> { ["projectId"] = projectId });
}
