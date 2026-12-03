using System;
using System.Drawing;
using System.Windows.Forms;

namespace ProjectForeman.WinForms.Theme
{
    /// <summary>
    /// Özel çizimlerde (köşe yarıçapı, çizgi kalınlığı, ikon boyutu) 96 DPI'a göre verilen ölçüleri ekran DPI'sına çevirir.
    /// Konum/boyutları WinForms'un AutoScaleMode.Dpi ölçeklemesi yapar; bu sınıf yalnızca OnPaint içindir.
    /// </summary>
    public static class Dpi
    {
        public static float Factor(Control control)
        {
#if MONO_PREVIEW
            using (Graphics g = control.CreateGraphics())
            {
                return g.DpiX / 96f;
            }
#else
            return control.DeviceDpi / 96f;
#endif
        }

        public static int Scale(Control control, int logical)
        {
            return (int)Math.Round(logical * Factor(control));
        }

        public static float Scale(Control control, float logical)
        {
            return logical * Factor(control);
        }
    }
}
