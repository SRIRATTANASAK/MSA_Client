using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MSA_Client.Views
{
    public partial class MSAReportWindow : Window
    {
        private readonly Guid _studyId;
        private readonly string _details;
        private readonly string _date;
        private readonly double _grrVal;
        private readonly double _percentGrr;

        public MSAReportWindow(Guid studyId, string details, string date, double grrVal, double percentGrr)
        {
            InitializeComponent();
            _studyId = studyId;
            _details = details;
            _date = date;
            _grrVal = grrVal;
            _percentGrr = percentGrr;

            Loaded += MSAReportWindow_Loaded;
        }

        private void MSAReportWindow_Loaded(object sender, RoutedEventArgs e)
        {
            ReportDetailsText.Text = _details;
            DateText.Text = _date;
            
            string status = _percentGrr < 10 ? "Acceptable" : (_percentGrr <= 30 ? "Marginal" : "Unacceptable");
            GrrStatusText.Text = $"{_percentGrr:F2}% ({status})";
            GrrStatusText.Foreground = _percentGrr < 10 
                ? new SolidColorBrush(Colors.Green) 
                : (_percentGrr <= 30 ? new SolidColorBrush(Colors.Orange) : new SolidColorBrush(Colors.Red));

            PopulateTables();
            DrawMockCharts();
        }

        private void PopulateTables()
        {
            // Set up mock VarComp statistics based on the %GRR value
            double totalVar = 1.31266;
            double grrVar = totalVar * (_percentGrr / 100.0);
            double repeatVar = grrVar * 0.45;
            double reprodVar = grrVar * 0.55;
            double partToPartVar = totalVar - grrVar;

            var varCompList = new List<VarCompItem>
            {
                new VarCompItem { Source = "Total Gage R&R", VarComp = grrVar, PercentContribution = (_grrVal != 0 ? grrVar / totalVar * 100 : 7.13) },
                new VarCompItem { Source = "  Repeatability", VarComp = repeatVar, PercentContribution = (_grrVal != 0 ? repeatVar / totalVar * 100 : 3.10) },
                new VarCompItem { Source = "  Reproducibility", VarComp = reprodVar, PercentContribution = (_grrVal != 0 ? reprodVar / totalVar * 100 : 4.03) },
                new VarCompItem { Source = "Part-to-Part", VarComp = partToPartVar, PercentContribution = (_grrVal != 0 ? partToPartVar / totalVar * 100 : 92.87) },
                new VarCompItem { Source = "Total Variation", VarComp = totalVar, PercentContribution = 100.00 }
            };
            VarCompGrid.ItemsSource = varCompList;

            // Study Var evaluations
            double totalSD = Math.Sqrt(totalVar);
            double grrSD = Math.Sqrt(grrVar);
            double repeatSD = Math.Sqrt(repeatVar);
            double reprodSD = Math.Sqrt(reprodVar);
            double partToPartSD = Math.Sqrt(partToPartVar);

            var studyVarList = new List<StudyVarItem>
            {
                new StudyVarItem { Source = "Total Gage R&R", StdDev = grrSD, StudyVar = 6 * grrSD, PercentStudyVar = grrSD / totalSD * 100 },
                new StudyVarItem { Source = "  Repeatability", StdDev = repeatSD, StudyVar = 6 * repeatSD, PercentStudyVar = repeatSD / totalSD * 100 },
                new StudyVarItem { Source = "  Reproducibility", StdDev = reprodSD, StudyVar = 6 * reprodSD, PercentStudyVar = reprodSD / totalSD * 100 },
                new StudyVarItem { Source = "Part-to-Part", StdDev = partToPartSD, StudyVar = 6 * partToPartSD, PercentStudyVar = partToPartSD / totalSD * 100 },
                new StudyVarItem { Source = "Total Variation", StdDev = totalSD, StudyVar = 6 * totalSD, PercentStudyVar = 100.00 }
            };
            StudyVarGrid.ItemsSource = studyVarList;

            int ndc = (int)Math.Max(1, Math.Round(1.41 * (partToPartSD / grrSD)));
            NdvsText.Text = $"Number of Distinct Categories (ndc) = {ndc}";
        }

        private void DrawMockCharts()
        {
            // Draw simulated charts on Canvas containers
            DrawLineChart(MeasurementByPartCanvas, new[] { 0.1, -0.8, 1.1, 0.3, -1.0, -0.1, 0.4, -0.3, 1.9, -1.5 });
            DrawControlChart(RChartCanvas, new[] { 0.35, 0.12, 0.17, 0.17, 0.12, 0.23, 0.16, 0.14, 0.27, 0.11 }, 0.18, 0.88, 0.0);
            DrawScatterChart(MeasurementByOperatorCanvas);
            DrawControlChart(XbarChartCanvas, new[] { 0.19, 0.16, 0.21, 0.0, 0.11, 0.08, -0.22, -0.25, -0.28, 0.15 }, 0.001, 0.35, -0.34);
            DrawInteractionChart(InteractionCanvas);
        }

        private void DrawLineChart(Canvas canvas, double[] points)
        {
            canvas.UpdateLayout();
            double width = canvas.ActualWidth > 0 ? canvas.ActualWidth : 450;
            double height = canvas.ActualHeight > 0 ? canvas.ActualHeight : 200;

            Polyline line = new Polyline { Stroke = Brushes.Black, StrokeThickness = 1.5 };
            double xStep = width / (points.Length + 1);

            for (int i = 0; i < points.Length; i++)
            {
                double x = xStep * (i + 1);
                // Map points to fit visually (scale offset)
                double y = height / 2 - (points[i] * 40);
                line.Points.Add(new Point(x, y));

                // Dot
                Ellipse dot = new Ellipse { Width = 6, Height = 6, Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1.5 };
                Canvas.SetLeft(dot, x - 3);
                Canvas.SetTop(dot, y - 3);
                canvas.Children.Add(dot);

                // Label
                TextBlock lbl = new TextBlock { Text = (i + 1).ToString(), FontSize = 9 };
                Canvas.SetLeft(lbl, x - 3);
                Canvas.SetTop(lbl, height - 15);
                canvas.Children.Add(lbl);
            }
            canvas.Children.Add(line);
        }

        private void DrawControlChart(Canvas canvas, double[] points, double mean, double ucl, double lcl)
        {
            canvas.UpdateLayout();
            double width = canvas.ActualWidth > 0 ? canvas.ActualWidth : 450;
            double height = canvas.ActualHeight > 0 ? canvas.ActualHeight : 200;
            double xStep = width / (points.Length + 1);

            // Draw limits
            double meanY = height / 2 - (mean * 40);
            double uclY = height / 2 - (ucl * 40);
            double lclY = height / 2 - (lcl * 40);

            // Red UCL line
            Line uclLine = new Line { X1 = 0, X2 = width, Y1 = uclY, Y2 = uclY, Stroke = Brushes.Red, StrokeThickness = 1 };
            canvas.Children.Add(uclLine);
            TextBlock uclLbl = new TextBlock { Text = $"UCL={ucl:F3}", FontSize = 9, Foreground = Brushes.Red };
            Canvas.SetLeft(uclLbl, width - 55); Canvas.SetTop(uclLbl, uclY - 12);
            canvas.Children.Add(uclLbl);

            // Green Mean line
            Line meanLine = new Line { X1 = 0, X2 = width, Y1 = meanY, Y2 = meanY, Stroke = Brushes.Green, StrokeThickness = 1 };
            canvas.Children.Add(meanLine);
            TextBlock meanLbl = new TextBlock { Text = $"Mean={mean:F3}", FontSize = 9, Foreground = Brushes.Green };
            Canvas.SetLeft(meanLbl, width - 60); Canvas.SetTop(meanLbl, meanY - 12);
            canvas.Children.Add(meanLbl);

            // Red LCL line
            Line lclLine = new Line { X1 = 0, X2 = width, Y1 = lclY, Y2 = lclY, Stroke = Brushes.Red, StrokeThickness = 1 };
            canvas.Children.Add(lclLine);

            Polyline line = new Polyline { Stroke = Brushes.Black, StrokeThickness = 1.5 };
            for (int i = 0; i < points.Length; i++)
            {
                double x = xStep * (i + 1);
                double y = height / 2 - (points[i] * 40);
                line.Points.Add(new Point(x, y));

                Ellipse dot = new Ellipse { Width = 5, Height = 5, Fill = Brushes.Black };
                Canvas.SetLeft(dot, x - 2.5);
                Canvas.SetTop(dot, y - 2.5);
                canvas.Children.Add(dot);
            }
            canvas.Children.Add(line);
        }

        private void DrawScatterChart(Canvas canvas)
        {
            canvas.UpdateLayout();
            double width = canvas.ActualWidth > 0 ? canvas.ActualWidth : 450;
            double height = canvas.ActualHeight > 0 ? canvas.ActualHeight : 200;

            // Draw Operator A, B, C scatter points
            double[] opsX = { width * 0.25, width * 0.5, width * 0.75 };
            string[] opNames = { "A", "B", "C" };
            Random rand = new Random();

            for (int o = 0; o < 3; o++)
            {
                double x = opsX[o];
                for (int i = 0; i < 15; i++)
                {
                    double yOffset = (rand.NextDouble() - 0.5) * 80;
                    double y = height / 2 + yOffset;

                    Ellipse pt = new Ellipse { Width = 5, Height = 5, Stroke = Brushes.Black, StrokeThickness = 1, Fill = Brushes.Transparent };
                    Canvas.SetLeft(pt, x - 2.5);
                    Canvas.SetTop(pt, y - 2.5);
                    canvas.Children.Add(pt);
                }

                TextBlock lbl = new TextBlock { Text = opNames[o], FontSize = 10, FontWeight = FontWeights.Bold };
                Canvas.SetLeft(lbl, x - 4);
                Canvas.SetTop(lbl, height - 18);
                canvas.Children.Add(lbl);
            }
        }

        private void DrawInteractionChart(Canvas canvas)
        {
            canvas.UpdateLayout();
            double width = canvas.ActualWidth > 0 ? canvas.ActualWidth : 450;
            double height = canvas.ActualHeight > 0 ? canvas.ActualHeight : 200;

            double[] op1 = { 0.1, -0.8, 1.1, 0.3, -1.0, -0.1, 0.4, -0.3, 1.9, -1.5 };
            double[] op2 = { 0.15, -0.75, 1.15, 0.35, -1.05, -0.05, 0.45, -0.25, 1.85, -1.55 };
            double[] op3 = { 0.05, -0.85, 1.05, 0.25, -0.95, -0.15, 0.35, -0.35, 1.95, -1.45 };

            Brush[] brushes = { Brushes.Black, Brushes.Red, Brushes.Green };
            double[][] data = { op1, op2, op3 };

            double xStep = width / 12;

            for (int o = 0; o < 3; o++)
            {
                Polyline line = new Polyline { Stroke = brushes[o], StrokeThickness = 1 };
                for (int i = 0; i < 10; i++)
                {
                    double x = xStep * (i + 1);
                    double y = height / 2 - (data[o][i] * 35);
                    line.Points.Add(new Point(x, y));

                    Ellipse pt = new Ellipse { Width = 4, Height = 4, Fill = brushes[o] };
                    Canvas.SetLeft(pt, x - 2);
                    Canvas.SetTop(pt, y - 2);
                    canvas.Children.Add(pt);
                }
                canvas.Children.Add(line);
            }
        }
    }

    public class VarCompItem
    {
        public string Source { get; set; } = "";
        public double VarComp { get; set; }
        public double PercentContribution { get; set; }
    }

    public class StudyVarItem
    {
        public string Source { get; set; } = "";
        public double StdDev { get; set; }
        public double StudyVar { get; set; }
        public double PercentStudyVar { get; set; }
        public double PercentTolerance { get; set; }
    }
}
