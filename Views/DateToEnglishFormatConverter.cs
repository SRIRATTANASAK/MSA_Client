using System;
using System.Windows.Data;

namespace MSA_Client.Views
{
    public class DateToEnglishFormatConverter : IValueConverter
    {
        public static string Format(object? value)
        {
            if (value == null || value == DBNull.Value)
                return "-";

            DateTime dt;
            if (value is DateTime dateTime)
            {
                dt = dateTime;
            }
            else if (DateTime.TryParse(value.ToString(), out DateTime parsed))
            {
                dt = parsed;
            }
            else
            {
                return value.ToString() ?? "-";
            }

            string monthStr = dt.Month switch
            {
                1 => "Jan",
                2 => "Feb",
                3 => "Mar",
                4 => "Apr",
                5 => "May",
                6 => "Jun",
                7 => "July",
                8 => "Aug",
                9 => "Sep",
                10 => "Oct",
                11 => "Nov",
                12 => "Dec",
                _ => dt.ToString("MMM", new System.Globalization.CultureInfo("en-US"))
            };

            return $"{dt.Day} {monthStr} {dt.Year}";
        }

        public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
        {
            if (value == null || value == DBNull.Value)
                return "-";

            DateTime dt;
            if (value is DateTime dateTime)
            {
                dt = dateTime;
            }
            else if (DateTime.TryParse(value.ToString(), out DateTime parsed))
            {
                dt = parsed;
            }
            else
            {
                return value.ToString() ?? "-";
            }

            string monthStr = dt.Month switch
            {
                1 => "Jan",
                2 => "Feb",
                3 => "Mar",
                4 => "Apr",
                5 => "May",
                6 => "Jun",
                7 => "July",
                8 => "Aug",
                9 => "Sep",
                10 => "Oct",
                11 => "Nov",
                12 => "Dec",
                _ => dt.ToString("MMM", new System.Globalization.CultureInfo("en-US"))
            };

            string dateStr = $"{dt.Day} {monthStr} {dt.Year}";
            if (parameter?.ToString() == "DateTime")
            {
                return $"{dateStr} {dt:HH:mm}";
            }
            return dateStr;
        }

        public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
