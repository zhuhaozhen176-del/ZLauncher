using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;

namespace QidongqiPortable
{
    internal static class OnboardingUiTests
    {
        private static T Field<T>(object owner, string name)
        {
            return (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);
        }

        private static Button FindButton(Control root, string text)
        {
            foreach (Control child in root.Controls)
            {
                var button = child as Button;
                if (button != null && button.Text.Contains(text)) return button;
                var found = FindButton(child, text);
                if (found != null) return found;
            }
            return null;
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        [STAThread]
        public static void Main()
        {
            using (var form = new MainForm { Opacity = 0, ShowInTaskbar = false })
            {
                form.Show();
                var tabs = Field<TabControl>(form, "tabs");
                var newGame = FindButton(tabs.TabPages[0], "新游戏");
                var import = FindButton(tabs.TabPages[0], "导入整合包");
                var emptyLoad = Field<Button>(form, "officialEmptyLoadButton");
                Check(newGame != null && import != null, "首页双入口存在");
                Check(newGame.Right < import.Left, "首页按钮没有重叠");
                Check(!emptyLoad.Visible, "本机资源页不显示官方空列表按钮");

                newGame.PerformClick();
                Check(tabs.SelectedIndex == 1, "新游戏进入游戏资源库");
                Check(Field<bool>(form, "officialMode"), "新游戏切换到官方版本页");
                Check(emptyLoad.Visible, "未加载时显示列表中央加载按钮");

                var versions = Field<List<OfficialVersion>>(form, "officialVersions");
                versions.Add(new OfficialVersion { id = "1.20.1", type = "release" });
                form.GetType().GetMethod("RefreshOfficialRows", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(form, null);
                Check(!emptyLoad.Visible, "有官方版本时隐藏空列表按钮");
                versions.Clear();
                form.GetType().GetMethod("RefreshOfficialRows", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(form, null);
                Check(emptyLoad.Visible, "重新进入未加载状态时显示按钮");
            }
            Console.WriteLine("Onboarding UI tests passed.");
        }
    }
}
