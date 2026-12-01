using System.Windows;

namespace MSA_Client.Views
{
    public partial class CriteriaWindow : Window
    {
        public CriteriaWindow()
        {
            InitializeComponent();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
