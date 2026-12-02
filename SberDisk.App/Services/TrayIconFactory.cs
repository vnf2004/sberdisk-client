using System.Drawing;
using System.Drawing.Drawing2D;

namespace SberDisk.App.Services;

internal static class TrayIconFactory
{
    public static Icon Create(bool healthy)
    {
        var bmp = new Bitmap(16, 16);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var brush = new SolidBrush(healthy ? Color.White : Color.FromArgb(220, 40, 40));
            using var border = new Pen(healthy ? Color.FromArgb(60, 60, 60) : Color.FromArgb(120, 0, 0), 1);
            g.FillEllipse(brush, 1, 1, 13, 13);
            g.DrawEllipse(border, 1, 1, 13, 13);
            using var disk = new SolidBrush(healthy ? Color.FromArgb(40, 120, 200) : Color.FromArgb(80, 0, 0));
            g.FillRectangle(disk, 4, 6, 8, 5);
        }

        return Icon.FromHandle(bmp.GetHicon());
    }
}
