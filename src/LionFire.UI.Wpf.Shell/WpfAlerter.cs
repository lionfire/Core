using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;

namespace LionFire.Alerting
{

    public class WpfAlerter : IAlerter
    {
        public string DefaultTitle = "Notice";

        // IAlerter gained IsAlertOpen after this class was written. MessageBox.Show is modal and
        // blocks its thread for the alert's whole lifetime, so an alert is open exactly while
        // Alert() is on the stack.
        public bool IsAlertOpen { get; private set; }

        public void Alert(Alert alert)
        {
            IsAlertOpen = true;
            try { AlertImpl(alert); }
            finally { IsAlertOpen = false; }
        }

        private void AlertImpl(Alert alert)
        {
            if (alert.Flags.HasFlag(AlertFlags.TextEntry)) { System.Windows.MessageBox.Show("TODO: dialog with text entry."); }

            System.Windows.MessageBox.Show(
                alert.Message
                + (alert.Detail == null ? "" : alert.Detail.ToString() + System.Environment.NewLine) 
                + (alert.Exception == null ? "":alert.Exception.ToString()),
                (alert.Title ?? (Char.IsLetter(alert.LogLevel.ToString()[0]) ? alert.LogLevel.ToString() : DefaultTitle)), MessageBoxButton.OK
            );
            
        }

     
    }
}
