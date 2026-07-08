using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;

namespace MSA_Client.Services
{
    public static class MsaExcelService
    {
        public static void ExportTemplate(string filePath, string studyType, DataTable dataTable)
        {
            OfficeOpenXml.ExcelPackage.LicenseContext = OfficeOpenXml.LicenseContext.NonCommercial;
            using var package = new OfficeOpenXml.ExcelPackage();
            var worksheet = package.Workbook.Worksheets.Add("MSA Data");

            // Filter out calculations: Skip 'Range' columns and 'Median' / 'Mean' rows
            List<int> validColIndices = new();
            int targetColIndex = 1;
            for (int c = 0; c < dataTable.Columns.Count; c++)
            {
                string colName = dataTable.Columns[c].ColumnName;
                if (!colName.EndsWith("_Range") && colName != "Average" && colName != "Range" && colName != "Results")
                {
                    validColIndices.Add(c);
                    worksheet.Cells[1, targetColIndex].Value = colName;
                    targetColIndex++;
                }
            }

            int targetRowIndex = 2;
            for (int r = 0; r < dataTable.Rows.Count; r++)
            {
                string rowHeader = dataTable.Rows[r][0]?.ToString() ?? "";
                if (studyType == "Linearity & Bias Study")
                {
                    if (rowHeader != "Reference Value, x" && !int.TryParse(rowHeader, out _))
                    {
                        continue;
                    }
                }
                else
                {
                    if (rowHeader == "Median" || rowHeader == "Mean" || rowHeader == "Observed Average" || rowHeader == "Bias")
                        continue;
                }

                for (int i = 0; i < validColIndices.Count; i++)
                {
                    worksheet.Cells[targetRowIndex, i + 1].Value = dataTable.Rows[r][validColIndices[i]];
                }
                targetRowIndex++;
            }

            package.SaveAs(new FileInfo(filePath));
        }

        public static (DataTable tempTable, List<string> operatorNames, int maxOp, int maxTrial) ImportTemplate(string filePath, string studyType)
        {
            OfficeOpenXml.ExcelPackage.LicenseContext = OfficeOpenXml.LicenseContext.NonCommercial;
            using var package = new OfficeOpenXml.ExcelPackage(new FileInfo(filePath));
            var worksheet = package.Workbook.Worksheets.First();

            if (worksheet == null)
            {
                throw new InvalidDataException("No worksheets found in file.");
            }

            int colCount = worksheet.Dimension?.End.Column ?? 0;
            int rowCount = worksheet.Dimension?.End.Row ?? 0;

            var tempTable = new DataTable();
            var operatorNames = new List<string>();
            int maxOp = 0;
            int maxTrial = 0;

            if (studyType == "Linearity & Bias Study")
            {
                // First column is "Trials"
                tempTable.Columns.Add("Trials", typeof(string));

                // Add columns for each Part
                for (int c = 2; c <= colCount; c++)
                {
                    string header = worksheet.Cells[1, c].Text;
                    if (!string.IsNullOrEmpty(header))
                    {
                        tempTable.Columns.Add(header, typeof(object));
                    }
                }

                var trialRows = new List<DataRow>();
                DataRow? excelAvgRow = null;
                DataRow? excelRefRow = null;
                DataRow? excelBiasRow = null;

                // Populate rows from excel data
                for (int r = 2; r <= rowCount; r++)
                {
                    string label = worksheet.Cells[r, 1].Text;
                    if (string.IsNullOrEmpty(label)) continue;

                    var row = tempTable.NewRow();
                    row["Trials"] = label;

                    for (int c = 2; c <= colCount; c++)
                    {
                        string colName = worksheet.Cells[1, c].Text;
                        if (tempTable.Columns.Contains(colName))
                        {
                            string cellText = worksheet.Cells[r, c].Text;
                            if (double.TryParse(cellText, out double val))
                            {
                                row[colName] = val;
                            }
                            else
                            {
                                row[colName] = cellText;
                            }
                        }
                    }

                    if (int.TryParse(label, out _))
                    {
                        trialRows.Add(row);
                    }
                    else if (label == "Observed Average")
                    {
                        excelAvgRow = row;
                    }
                    else if (label == "Reference Value, x")
                    {
                        excelRefRow = row;
                    }
                    else if (label == "Bias")
                    {
                        excelBiasRow = row;
                    }
                }

                // Add trials in order
                foreach (var tr in trialRows)
                {
                    tempTable.Rows.Add(tr);
                }

                // Add Observed Average
                if (excelAvgRow == null)
                {
                    excelAvgRow = tempTable.NewRow();
                    excelAvgRow["Trials"] = "Observed Average";
                    for (int c = 1; c < tempTable.Columns.Count; c++) excelAvgRow[c] = 0.0;
                }
                tempTable.Rows.Add(excelAvgRow);

                // Add Reference Value
                if (excelRefRow == null)
                {
                    excelRefRow = tempTable.NewRow();
                    excelRefRow["Trials"] = "Reference Value, x";
                    for (int c = 1; c < tempTable.Columns.Count; c++) excelRefRow[c] = 0.0;
                }
                tempTable.Rows.Add(excelRefRow);

                // Add Bias
                if (excelBiasRow == null)
                {
                    excelBiasRow = tempTable.NewRow();
                    excelBiasRow["Trials"] = "Bias";
                    for (int c = 1; c < tempTable.Columns.Count; c++) excelBiasRow[c] = 0.0;
                }
                tempTable.Rows.Add(excelBiasRow);

                maxTrial = trialRows.Count;
            }
            else if (studyType == "Stability Study")
            {
                int trialsCount = 0;
                for (int c = 3; c <= colCount; c++)
                {
                    string header = worksheet.Cells[1, c].Text;
                    if (header.StartsWith("Trial "))
                    {
                        trialsCount++;
                    }
                }
                if (trialsCount < 2) trialsCount = 5; // fallback default

                tempTable.Columns.Add("Subgroup_No", typeof(int));
                tempTable.Columns.Add("Sample_Time", typeof(DateTime));
                for (int t = 1; t <= trialsCount; t++)
                {
                    tempTable.Columns.Add($"Trial {t}", typeof(double));
                }
                tempTable.Columns.Add("Average", typeof(double));
                tempTable.Columns.Add("Range", typeof(double));
                tempTable.Columns.Add("Results", typeof(string));

                for (int r = 2; r <= rowCount; r++)
                {
                    string subText = worksheet.Cells[r, 1].Text;
                    if (string.IsNullOrEmpty(subText)) continue;

                    var row = tempTable.NewRow();
                    int.TryParse(subText, out int subgroup);
                    DateTime.TryParse(worksheet.Cells[r, 2].Text, out DateTime sampleTime);

                    row["Subgroup_No"] = subgroup;
                    row["Sample_Time"] = sampleTime;

                    for (int t = 1; t <= trialsCount; t++)
                    {
                        double.TryParse(worksheet.Cells[r, 2 + t].Text, out double val);
                        row[$"Trial {t}"] = val;
                    }
                    row["Average"] = 0.0;
                    row["Range"] = 0.0;
                    row["Results"] = "";
                    tempTable.Rows.Add(row);
                }
                maxTrial = trialsCount;
            }
            else if (studyType == "Attribute Agreement")
            {
                tempTable.Columns.Add("Parts", typeof(string));
                tempTable.Columns.Add("Reference", typeof(double));

                var uniqueAppraisers = new List<string>();
                int maxTrials = 1;

                for (int c = 3; c <= colCount; c++)
                {
                    string header = worksheet.Cells[1, c].Text;
                    if (header.Contains("_Trial "))
                    {
                        var partsSplit = header.Split(new[] { "_Trial " }, StringSplitOptions.None);
                        if (partsSplit.Length >= 2)
                        {
                            string appName = partsSplit[0];
                            int.TryParse(partsSplit[1], out int trialNum);
                            if (!uniqueAppraisers.Contains(appName))
                            {
                                uniqueAppraisers.Add(appName);
                            }
                            if (trialNum > maxTrials)
                            {
                                maxTrials = trialNum;
                            }
                        }
                    }
                }

                operatorNames.AddRange(uniqueAppraisers);
                maxOp = uniqueAppraisers.Count;
                maxTrial = maxTrials;

                for (int o = 0; o < maxOp; o++)
                {
                    string appName = uniqueAppraisers[o];
                    for (int t = 1; t <= maxTrial; t++)
                    {
                        tempTable.Columns.Add($"{appName}_Trial {t}", typeof(double));
                    }
                }

                for (int r = 2; r <= rowCount; r++)
                {
                    var row = tempTable.NewRow();
                    row["Parts"] = worksheet.Cells[r, 1].Text;
                    double.TryParse(worksheet.Cells[r, 2].Text, out double refVal);
                    row["Reference"] = refVal;

                    for (int c = 3; c <= colCount; c++)
                    {
                        string colName = worksheet.Cells[1, c].Text;
                        if (tempTable.Columns.Contains(colName))
                        {
                            double.TryParse(worksheet.Cells[r, c].Text, out double val);
                            row[colName] = val;
                        }
                    }
                    tempTable.Rows.Add(row);
                }
            }
            else // GRR (Xbar-R, ANOVA, Attribute)
            {
                tempTable.Columns.Add("Parts", typeof(string));

                // Parse header to count trials/operators
                maxOp = 1;
                maxTrial = 1;
                for (int c = 2; c <= colCount; c++)
                {
                    string header = worksheet.Cells[1, c].Text;
                    if (header.StartsWith("Setup #") && header.Contains("_Trial "))
                    {
                        var parts1 = header.Split('_');
                        if (parts1.Length >= 2)
                        {
                            int.TryParse(parts1[0].Replace("Setup #", ""), out int opNum);
                            int.TryParse(parts1[1].Replace("Trial ", ""), out int trialNum);
                            if (opNum > maxOp) maxOp = opNum;
                            if (trialNum > maxTrial) maxTrial = trialNum;
                        }
                    }
                }

                // Build DataTable schema matching expected columns
                for (int o = 1; o <= maxOp; o++)
                {
                    operatorNames.Add($"Operator#{o}");
                    for (int t = 1; t <= maxTrial; t++)
                    {
                        tempTable.Columns.Add($"Setup #{o}_Trial {t}", typeof(double));
                    }
                    tempTable.Columns.Add($"Setup #{o}_Range", typeof(double));
                }

                // Populate rows from excel data
                for (int r = 2; r <= rowCount; r++)
                {
                    var row = tempTable.NewRow();
                    row["Parts"] = worksheet.Cells[r, 1].Text;

                    for (int c = 2; c <= colCount; c++)
                    {
                        string colName = worksheet.Cells[1, c].Text;
                        if (tempTable.Columns.Contains(colName))
                        {
                            double.TryParse(worksheet.Cells[r, c].Text, out double val);
                            row[colName] = val;
                        }
                    }
                    // Initialize range columns with 0.0
                    for (int o = 1; o <= maxOp; o++)
                    {
                        row[$"Setup #{o}_Range"] = 0.0;
                    }
                    tempTable.Rows.Add(row);
                }

                // Insert calculation placeholder rows (Median, Mean)
                var medianRow = tempTable.NewRow();
                medianRow["Parts"] = "Median";
                for (int c = 1; c < tempTable.Columns.Count; c++) medianRow[c] = 0.0;
                tempTable.Rows.Add(medianRow);

                var meanRow = tempTable.NewRow();
                meanRow["Parts"] = "Mean";
                for (int c = 1; c < tempTable.Columns.Count; c++) meanRow[c] = 0.0;
                tempTable.Rows.Add(meanRow);
            }

            return (tempTable, operatorNames, maxOp, maxTrial);
        }
    }
}
