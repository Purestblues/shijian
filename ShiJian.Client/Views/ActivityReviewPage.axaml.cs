using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using ShiJian.Client.Servicers;
using ShiJian.Client.ViewModels;

namespace ShiJian.Client.Views;

public partial class ActivityReviewPage : UserControl
{
    private const double NarrowColumnBreakpoint = 820;
    private const double CompactKpiBreakpoint = 680;
    private bool _isNarrowLayout;

    public ActivityReviewPage()
    {
        InitializeComponent();
        Loaded += (_, _) => ApplyResponsiveLayout(Bounds.Width);
        SizeChanged += (_, e) => ApplyResponsiveLayout(e.NewSize.Width);
        if (!Design.IsDesignMode)
        {
            DataContext = ServiceLocator.GetRequiredService<ActivityReviewViewModel>();
        }
    }

    private void ApplyResponsiveLayout(double width)
    {
        if (width <= 0)
            return;

        var kpiGrid = this.FindControl<UniformGrid>("KpiGrid");
        if (kpiGrid == null)
        {
            foreach (var desc in this.GetVisualDescendants())
            {
                if (desc is UniformGrid ug && ug.Name == "KpiGrid")
                {
                    kpiGrid = ug;
                    break;
                }
            }
        }
        if (kpiGrid != null)
        {
            kpiGrid.Columns = width < CompactKpiBreakpoint ? 2 : 4;
        }

        if (MainColumnsGrid == null || PrimaryColumnPanel == null || SecondaryColumnPanel == null)
            return;

        var isNarrow = width < NarrowColumnBreakpoint;
        if (isNarrow == _isNarrowLayout && MainColumnsGrid.ColumnDefinitions.Count > 0)
            return;
        _isNarrowLayout = isNarrow;

        if (isNarrow)
        {
            MainColumnsGrid.ColumnDefinitions = ColumnDefinitions.Parse("*");
            Grid.SetColumn(PrimaryColumnPanel, 0);
            Grid.SetRow(PrimaryColumnPanel, 0);
            Grid.SetColumn(SecondaryColumnPanel, 0);
            Grid.SetRow(SecondaryColumnPanel, 1);
            SecondaryColumnPanel.Margin = new Thickness(0, 16, 0, 0);
        }
        else
        {
            MainColumnsGrid.ColumnDefinitions = ColumnDefinitions.Parse("*,20,340");
            Grid.SetColumn(PrimaryColumnPanel, 0);
            Grid.SetRow(PrimaryColumnPanel, 0);
            Grid.SetColumn(SecondaryColumnPanel, 2);
            Grid.SetRow(SecondaryColumnPanel, 0);
            SecondaryColumnPanel.Margin = new Thickness(0);
        }
    }
}
