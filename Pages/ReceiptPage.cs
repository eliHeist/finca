namespace FinanceTracker.Pages;

/// <summary>Full-screen view of a transaction's receipt photo.</summary>
public sealed class ReceiptPage : ContentPage
{
    public ReceiptPage(string title, string path)
    {
        Shell.SetNavBarIsVisible(this, false);
        this.SetDynamicResource(BackgroundColorProperty, "PageBackground");

        var heading = new Label
        {
            Text = title,
            FontSize = 18,
            FontAttributes = FontAttributes.Bold,
            LineBreakMode = LineBreakMode.TailTruncation,
            VerticalOptions = LayoutOptions.Center
        };
        heading.SetDynamicResource(Label.TextColorProperty, "TextPrimary");

        var share = new Button { Text = "Share", CornerRadius = 12, HeightRequest = 40 };
        share.SetDynamicResource(BackgroundColorProperty, "SurfaceAlt");
        share.SetDynamicResource(Button.TextColorProperty, "TextPrimary");
        share.Clicked += async (_, _) => await Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = title,
            File = new ShareFile(path, "image/jpeg")
        });

        var close = new Button { Text = "Close", CornerRadius = 12, HeightRequest = 40, TextColor = Colors.White };
        close.SetDynamicResource(BackgroundColorProperty, "Accent");
        close.Clicked += async (_, _) => await Navigation.PopModalAsync();

        var header = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto) },
            ColumnSpacing = 8
        };
        header.Add(heading, 0);
        header.Add(share, 1);
        header.Add(close, 2);

        var image = new Image
        {
            // Read into memory so the file is not held open (it may be replaced).
            Source = ImageSource.FromStream(() => new MemoryStream(File.ReadAllBytes(path))),
            Aspect = Aspect.AspectFit
        };

        var layout = new Grid
        {
            Padding = new Thickness(16, 24),
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Star) },
            RowSpacing = 16
        };
        layout.Add(header, 0, 0);
        layout.Add(image, 0, 1);

        Content = layout;
    }
}
