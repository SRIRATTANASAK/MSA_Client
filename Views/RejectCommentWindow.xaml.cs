using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MSA_Client.Views
{
    public partial class RejectCommentWindow : Window
    {
        private readonly List<PendingStudyItem> _items;
        public Dictionary<Guid, string> RejectionComments { get; private set; } = new();
        private readonly List<TextBox> _textBoxes = new();

        public RejectCommentWindow(List<PendingStudyItem> items)
        {
            InitializeComponent();
            _items = items;
            BuildGrid();
        }

        private void BuildGrid()
        {
            DynamicGrid.Children.Clear();
            DynamicGrid.RowDefinitions.Clear();
            DynamicGrid.ColumnDefinitions.Clear();

            int n = _items.Count;

            // Define Columns
            // Column 0: Labels
            DynamicGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            // Columns 1..n: Data columns
            for (int i = 0; i < n; i++)
            {
                DynamicGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220, GridUnitType.Pixel) });
            }

            // Define rows
            List<string> rowLabels = new()
            {
                "Control Number:",
                "Machine Name:",
                "Process:",
                "Parameter:",
                "Study Type",
                "Comment"
            };

            int totalRows = rowLabels.Count + 1; // +1 for the header "Reject Comment"
            for (int r = 0; r < totalRows; r++)
            {
                DynamicGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            // Row 0: Header "Reject Comment"
            var headerText = new TextBlock
            {
                Text = "Reject Comment",
                FontWeight = FontWeights.Bold,
                FontSize = 15,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 2, 5, 2)
            };
            var headerBorder = CreateCellBorder(0, 0, headerText, isHeader: true);
            Grid.SetColumnSpan(headerBorder, n + 1);
            DynamicGrid.Children.Add(headerBorder);

            // Row 1 to Row Labels Count: Values
            for (int r = 0; r < rowLabels.Count; r++)
            {
                string label = rowLabels[r];
                int rowIndex = r + 1;

                // Add label to Column 0
                var labelTextBlock = new TextBlock
                {
                    Text = label,
                    FontWeight = FontWeights.Bold,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(5, 2, 5, 2)
                };
                DynamicGrid.Children.Add(CreateCellBorder(rowIndex, 0, labelTextBlock, isHeader: false));

                // Add data for each column 1..n
                for (int c = 0; c < n; c++)
                {
                    var item = _items[c];
                    UIElement cellContent;

                    if (label == "Comment")
                    {
                        var tb = new TextBox
                        {
                            Height = 60,
                            VerticalContentAlignment = VerticalAlignment.Top,
                            Tag = item.StudyId,
                            TextWrapping = TextWrapping.Wrap,
                            AcceptsReturn = true,
                            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                            Padding = new Thickness(3)
                        };
                        _textBoxes.Add(tb);
                        cellContent = tb;
                    }
                    else
                    {
                        string val = "";
                        if (label == "Control Number:") val = item.ControlNo;
                        else if (label == "Machine Name:") val = item.MachineName;
                        else if (label == "Process:") val = item.ProcessName; // Map process to ProcessName
                        else if (label == "Parameter:") val = item.ParameterName; // Map parameter to ParameterName
                        else if (label == "Study Type") val = item.StudyType;

                        var textBlock = new TextBlock
                        {
                            Text = val ?? "-",
                            VerticalAlignment = VerticalAlignment.Center,
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(5, 2, 5, 2)
                        };
                        cellContent = textBlock;
                    }

                    DynamicGrid.Children.Add(CreateCellBorder(rowIndex, c + 1, cellContent, false));
                }
            }
        }

        private Border CreateCellBorder(int row, int col, UIElement content, bool isHeader)
        {
            var border = new Border
            {
                BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#333333")),
                BorderThickness = new Thickness(
                    col == 0 ? 1 : 0,
                    row == 0 ? 1 : 0,
                    1,
                    1),
                Background = isHeader ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F2F2F2")) : Brushes.White,
                Padding = new Thickness(5)
            };
            border.Child = content;
            Grid.SetRow(border, row);
            Grid.SetColumn(border, col);
            return border;
        }

        private void SubmitBtn_Click(object sender, RoutedEventArgs e)
        {
            RejectionComments.Clear();
            foreach (var tb in _textBoxes)
            {
                Guid id = (Guid)tb.Tag;
                string comment = tb.Text.Trim();
                if (string.IsNullOrEmpty(comment))
                {
                    MessageBox.Show("กรุณาระบุ Rejection Comment ให้ครบถ้วนทุกรายการ", "คำเตือน", MessageBoxButton.OK, MessageBoxImage.Warning);
                    tb.Focus();
                    return;
                }
                RejectionComments[id] = comment;
            }
            this.DialogResult = true;
            this.Close();
        }

        private void CancelBtn_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false;
            this.Close();
        }
    }
}
