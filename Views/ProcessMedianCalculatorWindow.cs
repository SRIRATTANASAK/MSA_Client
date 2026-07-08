using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace MSA_Client.Views
{
    public class ProcessMedianCalculatorWindow : Window
    {
        private TextBox _inputTextBox;
        private TextBlock _resultTextBlock;
        public double? CalculatedMedian { get; private set; }

        public ProcessMedianCalculatorWindow()
        {
            Title = "Calculate Process Median";
            Width = 350;
            Height = 400;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.NoResize;

            var mainStack = new StackPanel { Margin = new Thickness(15) };

            var descText = new TextBlock
            {
                Text = "Enter or paste at least 25 process average values (one per line):",
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10),
                FontSize = 12
            };
            mainStack.Children.Add(descText);

            _inputTextBox = new TextBox
            {
                Height = 180,
                AcceptsReturn = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                TextWrapping = TextWrapping.NoWrap
            };
            mainStack.Children.Add(_inputTextBox);

            _resultTextBlock = new TextBlock
            {
                Text = "Count: 0 | Median: -",
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 10, 0, 10),
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(30, 58, 138))
            };
            mainStack.Children.Add(_resultTextBlock);

            var buttonGrid = new Grid();
            buttonGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            buttonGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            buttonGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var calcBtn = new Button { Content = "Calculate", Height = 30 };
            calcBtn.Click += Calculate_Click;
            Grid.SetColumn(calcBtn, 0);
            buttonGrid.Children.Add(calcBtn);

            var okBtn = new Button { Content = "Use Value", Height = 30, IsEnabled = false };
            okBtn.Name = "UseValueButton";
            okBtn.Click += Ok_Click;
            Grid.SetColumn(okBtn, 2);
            buttonGrid.Children.Add(okBtn);

            mainStack.Children.Add(buttonGrid);
            Content = mainStack;
        }

        private void Calculate_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var lines = _inputTextBox.Text
                    .Split(new[] { '\r', '\n', ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(l => l.Trim())
                    .Where(l => !string.IsNullOrEmpty(l))
                    .Select(double.Parse)
                    .ToList();

                if (lines.Count < 25)
                {
                    MessageBox.Show($"Please enter at least 25 values (currently entered: {lines.Count}).", "Insufficient Data", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                lines.Sort();
                double median;
                int count = lines.Count;
                if (count % 2 == 0)
                {
                    median = (lines[count / 2 - 1] + lines[count / 2]) / 2.0;
                }
                else
                {
                    median = lines[count / 2];
                }

                CalculatedMedian = median;
                _resultTextBlock.Text = $"Count: {count} | Median: {median:F4}";

                var parentGrid = LogicalTreeHelper.GetParent(sender as Button) as Grid;
                if (parentGrid != null)
                {
                    var okBtn = parentGrid.Children
                        .Cast<UIElement>()
                        .FirstOrDefault(x => x is Button b && b.Name == "UseValueButton") as Button;
                    if (okBtn != null)
                    {
                        okBtn.IsEnabled = true;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error parsing values. Please ensure all values are valid numbers: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Ok_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
            Close();
        }
    }
}
