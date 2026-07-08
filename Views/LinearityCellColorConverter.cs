using System;
using System.Data;
using System.Globalization;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace MSA_Client.Views
{
    public class LinearityCellColorConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            if (values.Length < 2 || !(values[0] is DataGridCell cell) || !(values[1] is DataRowView rowView))
            {
                return parameter?.ToString() == "Bg" ? Brushes.Transparent : Brushes.Black;
            }

            if (cell.Column == null)
            {
                return parameter?.ToString() == "Bg" ? Brushes.Transparent : Brushes.Black;
            }

            string colName = cell.Column.Header?.ToString() ?? "";
            string rowHeader = "";
            if (rowView.Row.Table.Columns.Contains("Trials"))
            {
                rowHeader = rowView.Row["Trials"]?.ToString() ?? "";
            }
            bool isBackground = parameter?.ToString() == "Bg";

            if (rowHeader == "Bias Results")
            {
                if (colName == "Trials")
                {
                    return isBackground 
                        ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E3A8A")) // Dark blue
                        : Brushes.White;
                }

                string cellVal = rowView.Row[colName]?.ToString() ?? "";
                if (cellVal == "Pass")
                {
                    return isBackground 
                        ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DCFCE7")) // light green
                        : Brushes.Black;
                }
                else if (cellVal == "Fail")
                {
                    return isBackground 
                        ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEE2E2")) // light red
                        : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#991B1B")); // dark red
                }
                else
                {
                    return isBackground 
                        ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E3A8A")) // Dark blue
                        : Brushes.White;
                }
            }

            if (rowHeader == "p-value")
            {
                if (colName != "Trials")
                {
                    object cellObj = rowView.Row[colName];
                    if (cellObj != null && cellObj != DBNull.Value)
                    {
                        double pVal = 0;
                        bool isValid = false;
                        if (cellObj is double d)
                        {
                            pVal = d;
                            isValid = true;
                        }
                        else
                        {
                            isValid = double.TryParse(cellObj.ToString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out pVal);
                        }

                        if (isValid && pVal < 0.05)
                        {
                            return isBackground 
                                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEE2E2")) // light red
                                : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#991B1B")); // dark red
                        }
                    }
                }
            }

            return isBackground ? Brushes.Transparent : Brushes.Black;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
