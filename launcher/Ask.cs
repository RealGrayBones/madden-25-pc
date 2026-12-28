// A message or a question in the launcher's own look. The message boxes of Windows do not listen to a controller.
using System;
using System.Drawing;
using System.Windows.Forms;

namespace Madden25
{
    class Ask : Form
    {
        const int Wide = 620, Side = 28, Foot = 88, Most = 420;
        readonly string text;
        readonly FlatButton yes = new FlatButton(), no;
        readonly int high;

        public Ask(string text, string first, string second) : this(text, first, second, false) { }

        // Without a second button it only tells something. A careful one starts on the second button.
        public Ask(string text, string first, string second, bool careful)
        {
            this.text = text;
            Text = "Madden 25 PC";
            AccessibleRole = AccessibleRole.Dialog;
            AccessibleDescription = text;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Panel;
            DoubleBuffered = true;
            using (Graphics g = CreateGraphics())
            using (Font font = Theme.Font(16, FontStyle.Regular))
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.FormatFlags = StringFormatFlags.LineLimit;
                Theme.Smooth(g);
                high = Math.Min(Theme.Px(Most), (int)Math.Ceiling(g.MeasureString(text, font, Theme.Px(Wide - 2 * Side), format).Height) + Theme.Px(6));
            }
            ClientSize = new Size(Theme.Px(Wide), Theme.Px(Side) + high + Theme.Px(Foot));
            int right = Theme.Px(Wide - Side);
            if (second != null)
            {
                no = new FlatButton();
                right = Add(no, second, right, DialogResult.No) - Theme.Px(10);
            }
            Add(yes, first, right, second == null ? DialogResult.OK : DialogResult.Yes);
            yes.AccessibleDescription = text;
            Shown += delegate { Activate(); (careful ? no : yes).Focus(); };
        }

        int Add(FlatButton button, string name, int right, DialogResult result)
        {
            int width = Theme.Px(Math.Max(120, Lettering.Measure(name.ToUpperInvariant(), 11) + 44));
            button.Text = name;
            button.SetBounds(right - width, ClientSize.Height - Theme.Px(44 + 22), width, Theme.Px(44));
            button.Click += delegate { DialogResult = result; };
            Controls.Add(button);
            return right - width;
        }

        // In the middle of the launcher, and always on a screen.
        public DialogResult Over(Form owner)
        {
            Rectangle screen = Screen.FromControl(owner).WorkingArea, on = owner.Bounds;
            Location = new Point(Math.Max(screen.X, Math.Min(on.X + (on.Width - Width) / 2, screen.Right - Width)),
                                 Math.Max(screen.Y, Math.Min(on.Y + (on.Height - Height) / 2, screen.Bottom - Height)));
            return ShowDialog(owner);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ClassStyle |= 0x20000;    // Drop shadow
                return p;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Theme.Smooth(e.Graphics);
            Theme.Fill(e.Graphics, ClientRectangle, Theme.Panel);
            Theme.Frame(e.Graphics, ClientRectangle, Theme.Accent, Theme.Px(3));
            using (Font font = Theme.Font(16, FontStyle.Regular))
                Theme.Write(e.Graphics, text, font, Theme.Text, new RectangleF(Theme.Px(Side), Theme.Px(Side), Theme.Px(Wide - 2 * Side), high), StringAlignment.Near, StringAlignment.Near);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys key)
        {
            // As in a message box of Windows, to put an error into a report.
            if (key == (Keys.Control | Keys.C)) { try { Clipboard.SetText(text); } catch (System.Runtime.InteropServices.ExternalException) { } return true; }
            // Enter that is still held from the button that opened this is not an answer.
            if (key == Keys.Enter && (message.LParam.ToInt64() & 0x40000000) != 0) return true;
            return Press(key) || base.ProcessCmdKey(ref message, key);
        }

        // One key of the keyboard, or a button of the controller as a key.
        public bool Press(Keys key)
        {
            if (key == Keys.Escape) DialogResult = no == null ? DialogResult.OK : DialogResult.No;
            else if (key == Keys.Enter) (no != null && no.Focused ? no : yes).PerformClick();
            else if (key == Keys.Left || key == Keys.Up) yes.Focus();
            else if (key == Keys.Right || key == Keys.Down) { if (no != null) no.Focus(); }
            else return false;
            return true;
        }
    }
}
