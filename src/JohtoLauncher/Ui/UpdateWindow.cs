using System;
using System.Drawing;
using System.Windows.Forms;

namespace JohtoLauncher.Ui
{
    /// <summary>Aviso pequeño mientras el launcher se actualiza a sí mismo.</summary>
    internal sealed class UpdateWindow : Form
    {
        public UpdateWindow(Version version)
        {
            Theme.InitDpi();
            Text = "Ashenor";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ControlBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Papel;
            ForeColor = Theme.Tinta;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            float k = Theme.K;
            ClientSize = new Size((int)(360 * k), (int)(96 * k));
            Controls.Add(new Label
            {
                Name = "actualizando",
                Text = "Actualizando el launcher a la versión " + version + "…",
                Font = new Font("Yu Gothic UI", 13 * k, GraphicsUnit.Pixel),
                Bounds = new Rectangle((int)(20 * k), (int)(18 * k), (int)(320 * k), (int)(28 * k)),
            });
            Controls.Add(new ProgressBar
            {
                Style = ProgressBarStyle.Marquee,
                Bounds = new Rectangle((int)(20 * k), (int)(56 * k), (int)(320 * k), (int)(14 * k)),
            });
        }
    }
}
