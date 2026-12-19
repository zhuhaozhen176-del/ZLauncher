using System;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QidongqiPortable
{
    // A real modal dialog: the launcher cannot be used while an operation is running
    // or while the user is choosing the next step after completion.
    internal sealed class OperationProgressForm : Form
    {
        private readonly Label message = new Label();
        private readonly ProgressBar bar = new ProgressBar();
        private readonly Button cancel = new RoundedButton();
        private readonly Button primary = new RoundedButton();
        private readonly Button secondary = new RoundedButton();
        private readonly Action cancelOperation;
        private readonly string successMessage;
        private bool running = true;
        private bool cancelling;
        public string Failure { get; private set; }
        public bool WasCancelled { get; private set; }

        public OperationProgressForm(string title, string successMessage, string primaryText,
            string secondaryText, Action cancelOperation)
        {
            this.cancelOperation = cancelOperation;
            this.successMessage = successMessage;
            Text = title;
            ClientSize = new Size(560, 220);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ControlBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.White;
            var heading = new Label { Text = title, Location = new Point(24, 22), Size = new Size(510, 32),
                Font = new Font(Font, FontStyle.Bold), ForeColor = Color.FromArgb(19, 105, 199) };
            Controls.Add(heading);
            message.Text = "正在准备，请稍候……";
            message.Location = new Point(24, 66);
            message.Size = new Size(510, 49);
            message.AutoEllipsis = true;
            Controls.Add(message);
            bar.Location = new Point(24, 126);
            bar.Size = new Size(512, 18);
            bar.Style = ProgressBarStyle.Marquee;
            Controls.Add(bar);
            cancel.Text = "取消";
            cancel.Location = new Point(412, 163);
            cancel.Size = new Size(124, 37);
            cancel.Click += delegate
            {
                if (!running || !cancel.Enabled) return;
                cancelling = true;
                cancel.Enabled = false;
                message.Text = "正在取消，请稍候……";
                cancelOperation();
            };
            Controls.Add(cancel);
            primary.Text = primaryText;
            primary.Location = new Point(260, 163);
            primary.Size = new Size(132, 37);
            primary.Visible = false;
            primary.Click += delegate { DialogResult = DialogResult.Yes; Close(); };
            Controls.Add(primary);
            secondary.Text = secondaryText;
            secondary.Location = new Point(404, 163);
            secondary.Size = new Size(132, 37);
            secondary.Visible = false;
            secondary.Click += delegate { DialogResult = DialogResult.No; Close(); };
            Controls.Add(secondary);
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (running && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            };
        }

        public DialogResult Run(Form owner, Func<Task> operation)
        {
            Shown += async delegate
            {
                try
                {
                    await operation();
                    if (!IsDisposed && primary.Text.Length == 0) { running = false; DialogResult = DialogResult.Yes; Close(); }
                    else if (!IsDisposed) Complete();
                }
                catch (OperationCanceledException)
                {
                    WasCancelled = true;
                    if (!IsDisposed) FinishWithoutChoice("操作已取消。", null);
                }
                catch (Exception error)
                {
                    if (!IsDisposed) FinishWithoutChoice("操作失败：" + error.Message, error.Message);
                }
            };
            return ShowDialog(owner);
        }

        private void Complete()
        {
            running = false;
            bar.Style = ProgressBarStyle.Continuous;
            bar.Value = 100;
            message.Text = successMessage;
            cancel.Visible = false;
            primary.Visible = secondary.Visible = true;
            primary.Focus();
        }

        private void FinishWithoutChoice(string text, string failure)
        {
            running = false;
            Failure = failure;
            bar.Style = ProgressBarStyle.Continuous;
            bar.Value = 0;
            message.Text = text;
            cancel.Visible = false;
            primary.Visible = false;
            secondary.Text = "关闭";
            secondary.Visible = true;
            secondary.Location = new Point(404, 163);
            secondary.Focus();
        }

        public void Report(string text, int? percent = null)
        {
            if (IsDisposed || !running || cancelling) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((Action)(() => Report(text, percent))); } catch (InvalidOperationException) { }
                return;
            }
            message.Text = text.Length > 145 ? text.Substring(0, 145) + "…" : text;
            if (percent.HasValue)
            {
                bar.Style = ProgressBarStyle.Continuous;
                bar.Value = Math.Max(0, Math.Min(95, percent.Value));
            }
        }

        public void ReportOfficial(string line)
        {
            var match = Regex.Match(line, @"(\d+)\s*/\s*(\d+)\s*$");
            int done, total;
            if (match.Success && Int32.TryParse(match.Groups[1].Value, out done) &&
                Int32.TryParse(match.Groups[2].Value, out total) && total > 0)
                Report(line, (int)Math.Min(95, 90L * done / total));
            else Report(line);
        }

        public void ReportInstall(long done, long total, string text)
        {
            Report(text, total > 0 ? (int)Math.Min(95, 90L * done / total) : 0);
        }
    }
}
