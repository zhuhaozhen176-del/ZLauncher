using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QidongqiPortable
{
    internal static class LoaderSelectionTests
    {
        private static T Field<T>(object owner, string name)
        {
            return (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        [STAThread]
        public static void Main()
        {
            Application.EnableVisualStyles();
            using (var owner = new Form { Opacity = 0, ShowInTaskbar = false })
            {
                owner.Show();
                using (var dialog = new LoaderSelectionForm("1.20.1", async kind =>
                {
                    await Task.Delay(30);
                    Check(kind == "forge", "加载器请求错误");
                    return new LoaderVersionResult { loader_versions = new List<string> { "47.3.1" } };
                }))
                using (var timer = new Timer { Interval = 20 })
                {
                    dialog.Opacity = 0;
                    int stage = 0;
                    timer.Tick += delegate
                    {
                        var loader = Field<ComboBox>(dialog, "loader");
                        var next = Field<Button>(dialog, "next");
                        if (stage == 0)
                        {
                            Check(dialog.Modal, "加载器选择不是模态窗口");
                            loader.SelectedIndex = 2;
                            Check(!next.Enabled, "读取加载器版本期间仍可继续");
                            stage = 1;
                        }
                        else if (stage == 1 && next.Enabled)
                        {
                            Check(Field<ComboBox>(dialog, "version").SelectedItem.ToString() == "47.3.1", "版本列表未填充");
                            next.PerformClick();
                            stage = 2;
                            timer.Stop();
                        }
                    };
                    timer.Start();
                    Check(dialog.ShowDialog(owner) == DialogResult.OK, "加载器选择未完成");
                    Check(stage == 2 && dialog.Choice.Loader == "forge" && dialog.Choice.Version == "47.3.1", "Forge 选择未传递");
                }
            }
            Console.WriteLine("Loader selection tests passed");
        }
    }
}
