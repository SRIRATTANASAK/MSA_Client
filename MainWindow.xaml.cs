using System.Windows;
using System.Windows.Controls;
using MSA_Client.Models;
using MSA_Client.Views;

namespace MSA_Client
{
    public partial class MainWindow : Window
    {
        private User _currentUser;

        public MainWindow(User user)
        {
            InitializeComponent();
            _currentUser = user;
            InitUser(user);
            LoadBackgroundImage();
        }

        public void LoadBackgroundImage()
        {
            try
            {
                string settingFile = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "background_path.txt");
                string imagePath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Images", "background.png");

                if (System.IO.File.Exists(settingFile))
                {
                    string path = System.IO.File.ReadAllText(settingFile).Trim();
                    if (System.IO.File.Exists(path))
                    {
                        imagePath = path;
                    }
                }

                if (System.IO.File.Exists(imagePath))
                {
                    var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    bitmap.UriSource = new Uri(imagePath);
                    bitmap.EndInit();
                    AppBackgroundImage.Source = bitmap;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading background image: " + ex.Message);
            }
        }

        private void InitUser(User user)
        {
            _currentUser = user;

            string roleDisplay = user.Role;
            if (user.Role == "USER")
            {
                roleDisplay = "Process Owner";
            }
            UserNameText.Text = $"{user.Username} ({roleDisplay})";

            HideAllMenus();

            // ✅ ADMIN: can see all menus (1, 2, 3)
            if (user.Role == "ADMIN")
            {
                ShowAllMenus();
                // Start with empty Content to display background image
                MainContent.Content = null;
            }
            // ✅ PROCESS OWNER: can see menu 2 and 3
            else if (user.Role == "USER" || user.Role == "PROCESS")
            {
                MenuGRRGroup.Visibility = Visibility.Visible;
                MenuLinearity.Visibility = Visibility.Visible;
                MenuStability.Visibility = Visibility.Visible;
                Separator2.Visibility = Visibility.Visible;
                MenuSummary.Visibility = Visibility.Visible;
                MenuMappingSummary.Visibility = Visibility.Visible;
                // Start with empty Content to display background image
                MainContent.Content = null;
            }
            // ✅ VIEWER: can see menu 3
            else
            {
                MenuSummary.Visibility = Visibility.Visible;
                MenuMappingSummary.Visibility = Visibility.Visible;
                // Start with empty Content to display background image
                MainContent.Content = null;
            }
        }

        private void ShowAllMenus()
        {
            MenuMachine.Visibility = Visibility.Visible;
            MenuProcess.Visibility = Visibility.Visible;
            MenuParameter.Visibility = Visibility.Visible;
            MenuMapping.Visibility = Visibility.Visible;
            MenuUser.Visibility = Visibility.Visible;
            MenuApproval.Visibility = Visibility.Visible;
            MenuDataManagement.Visibility = Visibility.Visible;
            Separator1.Visibility = Visibility.Visible;

            MenuGRRGroup.Visibility = Visibility.Visible;
            MenuLinearity.Visibility = Visibility.Visible;
            MenuStability.Visibility = Visibility.Visible;
            Separator2.Visibility = Visibility.Visible;

            MenuSummary.Visibility = Visibility.Visible;
            MenuMappingSummary.Visibility = Visibility.Visible;
        }

        private void HideAllMenus()
        {
            MenuMachine.Visibility = Visibility.Collapsed;
            MenuProcess.Visibility = Visibility.Collapsed;
            MenuParameter.Visibility = Visibility.Collapsed;
            MenuMapping.Visibility = Visibility.Collapsed;
            MenuUser.Visibility = Visibility.Collapsed;
            MenuApproval.Visibility = Visibility.Collapsed;
            MenuDataManagement.Visibility = Visibility.Collapsed;
            Separator1.Visibility = Visibility.Collapsed;

            MenuGRRGroup.Visibility = Visibility.Collapsed;
            MenuLinearity.Visibility = Visibility.Collapsed;
            MenuStability.Visibility = Visibility.Collapsed;
            Separator2.Visibility = Visibility.Collapsed;

            MenuSummary.Visibility = Visibility.Collapsed;
            MenuMappingSummary.Visibility = Visibility.Collapsed;
        }

        // =========================
        // ✅ NAVIGATION
        // =========================

        private void Machine_Click(object sender, RoutedEventArgs e)
        {
            MainContent.Content = new MachineManagementView();
        }

        private void Process_Click(object sender, RoutedEventArgs e)
        {
            var view = new ProcessManagementView();
            view.InitRole(_currentUser);
            MainContent.Content = view;
        }

        private void GRR_Click(object sender, RoutedEventArgs e)
        {
            MainContent.Content = new MSAExecutionView(_currentUser, "Gage R&R");
        }

        private void GRR_Attribute_Click(object sender, RoutedEventArgs e)
        {
            MainContent.Content = new MSAExecutionView(_currentUser, "Attribute Agreement");
        }

        private void Linearity_Click(object sender, RoutedEventArgs e)
        {
            MainContent.Content = new MSAExecutionView(_currentUser, "Linearity & Bias Study");
        }

        private void Stability_Click(object sender, RoutedEventArgs e)
        {
            MainContent.Content = new MSAExecutionView(_currentUser, "Stability Study");
        }
        private void Parameter_Click(object sender, RoutedEventArgs e)
        {
            var view = new ParameterManagementView();
            view.InitRole(_currentUser);
            MainContent.Content = view;
        }

        private void Mapping_Click(object sender, RoutedEventArgs e)
        {
            MainContent.Content = new ControlMappingView(_currentUser);
        }

        private void User_Click(object sender, RoutedEventArgs e)
        {
            MainContent.Content = new UserManagementView();
        }

        private void Approval_Click(object sender, RoutedEventArgs e)
        {
            var view = new MSAApprovalView();
            view.InitRole(_currentUser);
            MainContent.Content = view;
        }

        private void DataManagement_Click(object sender, RoutedEventArgs e)
        {
            var view = new DataManagementView();
            view.InitRole(_currentUser);
            MainContent.Content = view;
        }

        private void Summary_Click(object sender, RoutedEventArgs e)
        {
            var view = new SummaryReportView();
            view.InitRole(_currentUser);
            MainContent.Content = view;
        }

        private void MappingSummary_Click(object sender, RoutedEventArgs e)
        {
            var view = new ControlMappingSummaryView();
            view.InitRole(_currentUser);
            MainContent.Content = view;
        }

        private void Logout_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("Logout?", "Confirm",
                MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            {
                Application.Current.Shutdown();
            }
        }
    }
}