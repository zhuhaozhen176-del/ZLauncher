using System;
using System.IO;
using System.Drawing;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace QidongqiPortable
{
    internal static class LocalizationTests
    {
        private static T Field<T>(object owner, string name)
        {
            return (T)owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(owner);
        }

        private static void Check(bool value, string description)
        {
            if (!value) throw new Exception(description);
        }

        [STAThread]
        private static void Main()
        {
            string preferenceDirectory = Path.Combine(Directory.GetCurrentDirectory(), "LanguageTest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(preferenceDirectory);
            try
            {
                Application.EnableVisualStyles();
                Localization.Initialize(preferenceDirectory);
                using (var form = new MainForm())
                {
                    form.Opacity = 0;
                    form.Show();
                    Localization.RefreshAll();
                    var settingsButton = Field<Button>(form, "headerSettingsButton");
                    Check(settingsButton.Text.Contains("设置"), "Chinese setting button missing");
                    var tabs = Field<TabControl>(form, "tabs");
                    settingsButton.PerformClick();
                    Check(tabs.SelectedTab.Text == "启动器设置", "Settings page not selected");
                    ComboBox language = null;
                    foreach (Control child in tabs.SelectedTab.Controls)
                        if (child is ComboBox) language = (ComboBox)child;
                    Check(language != null, "Language selector missing");
                    language.SelectedIndex = 1;
                    Check(settingsButton.Text.Contains("Settings"), "English button missing");
                    Check(tabs.SelectedTab.Text == "Launcher Settings", "Settings page not translated");
                    Check(File.ReadAllText(Path.Combine(preferenceDirectory, "language.json")).Contains("\"en\""), "Language was not persisted");
                    Check(form.Text.Contains("Z Launcher"), "Window title not translated");
                    PrintUntranslated(form);
                    form.Opacity = 1;
                    using (var preview = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(preview, new Rectangle(0, 0, preview.Width, preview.Height));
                        preview.Save(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "settings-preview.png"));
                    }
                    tabs.SelectedIndex = 0;
                    Application.DoEvents();
                    using (var preview = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(preview, new Rectangle(0, 0, preview.Width, preview.Height));
                        preview.Save(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "launch-en-preview.png"));
                    }
                    tabs.SelectedIndex = 1;
                    Application.DoEvents();
                    using (var preview = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(preview, new Rectangle(0, 0, preview.Width, preview.Height));
                        preview.Save(Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "library-en-preview.png"));
                    }
                    language.SelectedIndex = 0;
                    Check(settingsButton.Text.Contains("设置"), "Chinese switch-back failed");
                    form.Close();
                }
                Console.WriteLine("Localization tests passed");
            }
            finally { Directory.Delete(preferenceDirectory, true); }
        }

        private static void PrintUntranslated(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                if (!(child is TextBox) && !(child is ComboBox) &&
                    Regex.IsMatch(child.Text, "[一-龥]"))
                    Console.WriteLine("UNTRANSLATED: " + child.Text.Replace('\n', ' '));
                PrintUntranslated(child);
            }
        }
    }
}
