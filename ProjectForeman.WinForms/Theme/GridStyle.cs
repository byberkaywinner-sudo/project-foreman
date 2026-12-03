using System.Drawing;
using System.Windows.Forms;

namespace ProjectForeman.WinForms.Theme
{
    /// <summary>DataGridView için koyu, salt okunur tablo görünümü.</summary>
    public static class GridStyle
    {
        public static DataGridView Create()
        {
            var g = new DataGridView
            {
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                AllowUserToOrderColumns = false,
                RowHeadersVisible = false,
                MultiSelect = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersHeight = 34,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                BackgroundColor = Palette.Surface,
                GridColor = Palette.Border,
                EnableHeadersVisualStyles = false,
                ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithAutoHeaderText,
                Dock = DockStyle.Fill
            };

            g.DefaultCellStyle.BackColor = Palette.Surface;
            g.DefaultCellStyle.ForeColor = Palette.Text;
            g.DefaultCellStyle.SelectionBackColor = Palette.Selection;
            g.DefaultCellStyle.SelectionForeColor = Palette.Text;
            g.DefaultCellStyle.Font = UiFonts.Small;
            g.DefaultCellStyle.Padding = new Padding(6, 3, 6, 3);
            g.RowTemplate.Height = 32;
            g.RowTemplate.MinimumHeight = 28;
            g.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            g.AlternatingRowsDefaultCellStyle.BackColor = Palette.Blend(Palette.Surface, Palette.SurfaceRaised, 0.5);
            g.ColumnHeadersDefaultCellStyle.BackColor = Palette.SurfaceRaised;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Palette.TextMuted;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Palette.SurfaceRaised;
            g.ColumnHeadersDefaultCellStyle.Font = UiFonts.Caption;
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
            NativeTheme.ApplyDarkScrollBars(g);
            // Salt okunur tabloda ilk satırın otomatik seçili görünmesi yanıltıcı olur
            g.VisibleChanged += (s, e) => { if (g.Visible) g.ClearSelection(); };
            return g;
        }

        public static DataGridViewTextBoxColumn Column(string header, int width, bool fill = false, bool mono = false)
        {
            var c = new DataGridViewTextBoxColumn
            {
                HeaderText = header,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                AutoSizeMode = fill ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None
            };
            if (!fill) c.Width = width;
            if (mono) c.DefaultCellStyle.Font = UiFonts.CodeSmall;
            return c;
        }
    }
}
