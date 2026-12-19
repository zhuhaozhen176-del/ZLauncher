using System;
using System.Drawing;
using System.Windows.Forms;

namespace QidongqiPortable
{
    internal static class DeleteIconRenderTests
    {
        [STAThread]
        private static void Main()
        {
            using (var host = new Form { ClientSize = new Size(80, 80) })
            using (var button = new RoundedButton { Text = "", ShowCloseIcon = true,
                Location = new Point(10, 10), Size = new Size(34, 34),
                BackColor = Color.White, ForeColor = Color.Firebrick })
            using (var image = new Bitmap(34, 34))
            {
                button.FlatAppearance.BorderSize = 0;
                host.Controls.Add(button);
                host.CreateControl();
                button.CreateControl();
                button.DrawToBitmap(image, new Rectangle(0, 0, 34, 34));
                int redPixels = 0;
                for (int y = 8; y < 26; y++)
                    for (int x = 8; x < 26; x++)
                    {
                        var pixel = image.GetPixel(x, y);
                        if (pixel.R > 110 && pixel.R > pixel.G * 1.5 && pixel.R > pixel.B * 1.5)
                            redPixels++;
                    }
                if (redPixels < 12) throw new Exception("删除图标未绘制到按钮上；红色像素数：" + redPixels);
                Console.WriteLine("删除图标渲染通过；红色像素数：" + redPixels);
            }
        }
    }
}
