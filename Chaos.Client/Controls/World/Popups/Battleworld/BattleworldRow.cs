#region
using Chaos.Client.Controls.Components;
using Chaos.Client.Definitions;
using Chaos.Client.Rendering;
using Chaos.Client.Rendering.Definitions;
using Microsoft.Xna.Framework;
#endregion

namespace Chaos.Client.Controls.World.Popups.Battleworld;

/// <summary>One list row in the Battleworld lobby: label columns at set widths; click selects. Drawn like the College list rows.</summary>
public sealed class BattleworldRow : UIPanel
{
    //the College lists' selected-row colour, so the lists read alike
    private static readonly Color SelectedColor = new(156, 96, 12, 180);

    private readonly UILabel[] Columns;
    private readonly int[] ColumnX;
    private int WidthPx;

    public BattleworldRow(int width, int columnCount)
    {
        Width = width;
        WidthPx = width;
        Height = ViewModel.Battleworld.BattleworldLobbyLayout.ROW_HEIGHT;
        ColumnX = new int[columnCount];
        Columns = new UILabel[columnCount];

        for (var i = 0; i < columnCount; i++)
        {
            Columns[i] = new UILabel
            {
                Y = (Height - TextRenderer.CHAR_HEIGHT) / 2,
                Height = TextRenderer.CHAR_HEIGHT,
                ForegroundColor = LegendColors.White,
                IsHitTestVisible = false
            };
            AddChild(Columns[i]);
        }

        LayoutColumns();
    }

    public bool Selected
    {
        get;
        set
        {
            if (field == value)
                return;

            field = value;
            BackgroundColor = value ? SelectedColor : null;
        }
    }

    public event Action? Clicked;

    public override void OnClick(ClickEvent e)
    {
        if (e.Button != MouseButton.Left)
            return;

        Clicked?.Invoke();
        e.Handled = true;
    }

    /// <summary>Sets per-column widths (the records table sizes its columns to the headers it was sent).</summary>
    public void SetWidths(IReadOnlyList<int> widths)
    {
        var x = 0;

        for (var i = 0; i < ColumnX.Length; i++)
        {
            ColumnX[i] = i < widths.Count ? x : WidthPx;
            x += i < widths.Count ? widths[i] : 0;
        }

        LayoutColumns();
    }

    /// <summary>Shows a row's columns. Columns not given are left blank.</summary>
    public void Set(params (string Text, Color Color)[] columns)
    {
        for (var i = 0; i < Columns.Length; i++)
        {
            Columns[i].Text = i < columns.Length ? columns[i].Text : string.Empty;
            Columns[i].ForegroundColor = i < columns.Length ? columns[i].Color : LegendColors.White;
        }
    }

    private void LayoutColumns()
    {
        for (var i = 0; i < Columns.Length; i++)
        {
            var right = i + 1 < Columns.Length ? ColumnX[i + 1] : WidthPx;
            Columns[i].X = ColumnX[i] + 4;
            Columns[i].Width = Math.Max(0, right - ColumnX[i] - 8);
        }
    }
}
