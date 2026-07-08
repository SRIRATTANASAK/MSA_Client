using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using MSA_Client.Views;

namespace MSA_Client.Services
{
    public static class MsaCalculator
    {
        public static Dictionary<string, object> PerformCalculations(
            DataTable dataTable,
            string studyType,
            int operators,
            int parts,
            int trials,
            List<string> operatorNames)
        {
            if (dataTable == null || dataTable.Rows.Count == 0)
                throw new InvalidOperationException("No template or data loaded.");

            var summary = new Dictionary<string, object>();

            if (studyType == "Linearity & Bias Study")
            {
                List<double> refValues = new();
                List<double> biasValues = new();

                DataRow? avgRow = null;
                DataRow? refRow = null;
                DataRow? biasRow = null;
                DataRow? stdDevRow = null;
                DataRow? stdErrRow = null;
                DataRow? tStatRow = null;
                DataRow? pValRow = null;
                DataRow? upperRow = null;
                DataRow? lowerRow = null;
                DataRow? resultRow = null;

                foreach (DataRow row in dataTable.Rows)
                {
                    string label = row["Trials"]?.ToString() ?? "";
                    if (label == "Observed Average") avgRow = row;
                    else if (label == "Reference Value, x") refRow = row;
                    else if (label == "Bias, y" || label == "Bias") { biasRow = row; row["Trials"] = "Bias, y"; }
                    else if (label == "Std Dev, σ_repeatability") stdDevRow = row;
                    else if (label == "Std Err, σ_b") stdErrRow = row;
                    else if (label == "test statistic, t") tStatRow = row;
                    else if (label == "p-value") pValRow = row;
                    else if (label == "95% Upper Bounds") upperRow = row;
                    else if (label == "95% Lower Bounds") lowerRow = row;
                    else if (label == "Bias Results") resultRow = row;
                }

                if (avgRow == null) { avgRow = dataTable.NewRow(); avgRow["Trials"] = "Observed Average"; dataTable.Rows.Add(avgRow); }
                if (refRow == null) { refRow = dataTable.NewRow(); refRow["Trials"] = "Reference Value, x"; dataTable.Rows.Add(refRow); }
                if (biasRow == null) { biasRow = dataTable.NewRow(); biasRow["Trials"] = "Bias, y"; dataTable.Rows.Add(biasRow); }
                if (stdDevRow == null) { stdDevRow = dataTable.NewRow(); stdDevRow["Trials"] = "Std Dev, σ_repeatability"; dataTable.Rows.Add(stdDevRow); }
                if (stdErrRow == null) { stdErrRow = dataTable.NewRow(); stdErrRow["Trials"] = "Std Err, σ_b"; dataTable.Rows.Add(stdErrRow); }
                if (tStatRow == null) { tStatRow = dataTable.NewRow(); tStatRow["Trials"] = "test statistic, t"; dataTable.Rows.Add(tStatRow); }
                if (pValRow == null) { pValRow = dataTable.NewRow(); pValRow["Trials"] = "p-value"; dataTable.Rows.Add(pValRow); }
                if (upperRow == null) { upperRow = dataTable.NewRow(); upperRow["Trials"] = "95% Upper Bounds"; dataTable.Rows.Add(upperRow); }
                if (lowerRow == null) { lowerRow = dataTable.NewRow(); lowerRow["Trials"] = "95% Lower Bounds"; dataTable.Rows.Add(lowerRow); }
                if (resultRow == null) { resultRow = dataTable.NewRow(); resultRow["Trials"] = "Bias Results"; dataTable.Rows.Add(resultRow); }

                double df = trials > 1 ? trials - 1 : 1;

                // Compute statistics for each part column
                for (int p = 1; p <= parts; p++)
                {
                    string colName = $"{p}";
                    
                    var trialVals = new List<double>();
                    for (int t = 0; t < trials; t++)
                    {
                        trialVals.Add(Convert.ToDouble(dataTable.Rows[t][colName]));
                    }

                    double avg = Math.Round(trialVals.Average(), 3);
                    avgRow[colName] = avg;

                    double refVal = Convert.ToDouble(refRow[colName]);
                    double bias = Math.Round(avg - refVal, 3);
                    biasRow[colName] = bias;

                    double variance = trials > 1 ? trialVals.Sum(v => Math.Pow(v - avg, 2)) / (trials - 1) : 0;
                    double stdDev = Math.Round(Math.Sqrt(variance), 3);
                    stdDevRow[colName] = stdDev;

                    double stdErr = Math.Round(stdDev / Math.Sqrt(trials), 3);
                    stdErrRow[colName] = stdErr;

                    double tStat = stdErr != 0 ? Math.Round(bias / stdErr, 3) : 0;
                    tStatRow[colName] = tStat;

                    double pVal = 0.0;
                    if (stdErr == 0)
                    {
                        pVal = bias == 0 ? 1.0 : 0.0;
                    }
                    else
                    {
                        double xVal = df / (df + tStat * tStat);
                        pVal = Math.Round(IncompleteBeta(xVal, df / 2.0, 0.5), 3);
                    }
                    pValRow[colName] = pVal;

                    double tCrit = GetCriticalT(df, 0.975);
                    double lowerBound = Math.Round(bias - tCrit * stdErr, 3);
                    double upperBound = Math.Round(bias + tCrit * stdErr, 3);
                    lowerRow[colName] = lowerBound;
                    upperRow[colName] = upperBound;

                    resultRow[colName] = pVal > 0.05 ? "Pass" : "Fail";

                    // Add to linear regression dataset
                    for (int t = 0; t < trials; t++)
                    {
                        refValues.Add(refVal);
                        biasValues.Add(Convert.ToDouble(dataTable.Rows[t][colName]) - refVal);
                    }
                }

                // Simple Linear Regression
                int N = refValues.Count;
                double dfRegression = N - 2;

                double xMean = refValues.Average();
                double yMean = biasValues.Average();

                double sumSqX = 0;
                double sumSqY = 0;
                double sumProduct = 0;

                for (int i = 0; i < N; i++)
                {
                    double diffX = refValues[i] - xMean;
                    double diffY = biasValues[i] - yMean;
                    sumSqX += diffX * diffX;
                    sumSqY += diffY * diffY;
                    sumProduct += diffX * diffY;
                }

                double slope = sumSqX != 0 ? sumProduct / sumSqX : 0;
                double intercept = yMean - slope * xMean;

                // Residual sum of squares (SSE)
                double sse = sumSqY - slope * sumProduct;
                // Residual standard deviation (s from Linearity Study)
                double s = dfRegression > 0 ? Math.Sqrt(Math.Max(0, sse / dfRegression)) : 0;

                // Standard error of slope and intercept
                double seSlope = sumSqX != 0 ? s / Math.Sqrt(sumSqX) : 0;
                double seIntercept = sumSqX != 0 ? s * Math.Sqrt((1.0 / N) + (xMean * xMean) / sumSqX) : 0;

                // t-statistics
                double tSlope = seSlope != 0 ? slope / seSlope : 0;
                double tIntercept = seIntercept != 0 ? intercept / seIntercept : 0;

                // p-values for slope and intercept
                double pSlope = 0.0;
                double pIntercept = 0.0;
                if (dfRegression > 0)
                {
                    if (seSlope != 0)
                    {
                        double xSlope = dfRegression / (dfRegression + tSlope * tSlope);
                        pSlope = IncompleteBeta(xSlope, dfRegression / 2.0, 0.5);
                    }
                    else
                    {
                        pSlope = slope == 0 ? 1.0 : 0.0;
                    }

                    if (seIntercept != 0)
                    {
                        double xIntercept = dfRegression / (dfRegression + tIntercept * tIntercept);
                        pIntercept = IncompleteBeta(xIntercept, dfRegression / 2.0, 0.5);
                    }
                    else
                    {
                        pIntercept = intercept == 0 ? 1.0 : 0.0;
                    }
                }

                // t-critical
                double tCritical = dfRegression > 0 ? GetCriticalT(dfRegression, 0.975) : 0;

                // R^2
                double rSquared = sumSqY != 0 ? (slope * sumProduct) / sumSqY : 0;

                summary["Slope"] = slope;
                summary["Intercept"] = intercept;
                summary["AverageBias"] = yMean;
                summary["LinearityPercent"] = Math.Abs(slope) * 100;
                summary["RSquared"] = rSquared;
                summary["StandardDeviationRepeatability"] = s;
                summary["tSlope"] = tSlope;
                summary["tIntercept"] = tIntercept;
                summary["pSlope"] = pSlope;
                summary["pIntercept"] = pIntercept;
                summary["tCritical"] = tCritical;
            }
            else if (studyType == "Stability Study")
            {
                int n = 5;

                List<double> subgroupAverages = new List<double>();
                List<double> subgroupRanges = new List<double>();

                foreach (DataRow row in dataTable.Rows)
                {
                    if (row["Subgroup_No"] == DBNull.Value) continue;

                    List<double> trialValues = new List<double>();
                    for (int t = 1; t <= n; t++)
                    {
                        string colName = $"Trial {t}";
                        if (dataTable.Columns.Contains(colName) && row[colName] != DBNull.Value && !string.IsNullOrEmpty(row[colName].ToString()))
                        {
                            if (double.TryParse(row[colName].ToString(), out double val))
                            {
                                trialValues.Add(val);
                            }
                        }
                    }

                    if (trialValues.Count > 0)
                    {
                        double rowAvg = trialValues.Average();
                        double rowMin = trialValues.Min();
                        double rowMax = trialValues.Max();
                        double rowRange = rowMax - rowMin;

                        row["Average"] = Math.Round(rowAvg, 4);
                        row["Range"] = Math.Round(rowRange, 4);

                        subgroupAverages.Add(rowAvg);
                        subgroupRanges.Add(rowRange);
                    }
                }

                double xDoubleBar = subgroupAverages.Count > 0 ? subgroupAverages.Average() : 0.0;
                double rBar = subgroupRanges.Count > 0 ? subgroupRanges.Average() : 0.0;

                // Lookup SPC constants for n
                double A2 = 0.577;
                double D3 = 0.000;
                double D4 = 2.114;
                if (MsaConstants.SpcConstants.TryGetValue(n, out var factors))
                {
                    A2 = factors.A2;
                    D3 = factors.D3;
                    D4 = factors.D4;
                }

                double uclX = xDoubleBar + A2 * rBar;
                double lclX = xDoubleBar - A2 * rBar;
                double uclR = D4 * rBar;
                double lclR = D3 * rBar;

                summary["Calculated_Xbarbar"] = xDoubleBar;
                summary["Calculated_Rbar"] = rBar;
                summary["A2"] = A2;
                summary["D3"] = D3;
                summary["D4"] = D4;
                summary["Calculated_UCL_X"] = uclX;
                summary["Calculated_LCL_X"] = lclX;
                summary["Calculated_UCL_R"] = uclR;
                summary["Calculated_LCL_R"] = lclR;
            }
            else if (studyType == "Attribute Agreement")
            {
                // Attribute Agreement Analysis
                // dataTable columns: "Parts", "Reference", and for each appraiser name: "{appraiserName}_Trial {t}"
                
                var appraisers = new List<string>(operatorNames);
                while (appraisers.Count < operators)
                {
                    appraisers.Add($"Appraiser {Convert.ToChar('A' + appraisers.Count)}");
                }

                var withinAppraiser = new List<Dictionary<string, object>>();
                var withinAppraiserRef = new List<Dictionary<string, object>>();
                var kappaBetween = new List<Dictionary<string, object>>();
                var kappaRef = new List<Dictionary<string, object>>();
                var effectivenessList = new List<Dictionary<string, object>>();

                int totalInspected = parts;

                int totalMatchBetweenAppraisers = 0;
                int totalMatchBetweenAppraisersAndRef = 0;

                for (int p = 0; p < parts; p++)
                {
                    var row = dataTable.Rows[p];
                    int refVal = Convert.ToInt32(row["Reference"]);

                    bool allAppraisersAgreeOnThisPart = true;
                    int firstVal = -1;

                    for (int o = 0; o < operators; o++)
                    {
                        string appName = appraisers[o];
                        for (int t = 1; t <= trials; t++)
                        {
                            string colName = $"{appName}_Trial {t}";
                            int val = Convert.ToInt32(row[colName]);
                            if (firstVal == -1)
                            {
                                firstVal = val;
                            }
                            else if (val != firstVal)
                            {
                                allAppraisersAgreeOnThisPart = false;
                            }
                        }
                    }

                    if (allAppraisersAgreeOnThisPart)
                    {
                        totalMatchBetweenAppraisers++;
                        if (firstVal == refVal)
                        {
                            totalMatchBetweenAppraisersAndRef++;
                        }
                    }
                }

                double pctMatchBetween = totalInspected > 0 ? (double)totalMatchBetweenAppraisers / totalInspected * 100.0 : 0.0;
                double pctMatchBetweenAndRef = totalInspected > 0 ? (double)totalMatchBetweenAppraisersAndRef / totalInspected * 100.0 : 0.0;

                summary["BetweenAppraisersInspection"] = totalInspected;
                summary["BetweenAppraisersMatch"] = totalMatchBetweenAppraisers;
                summary["BetweenAppraisersPct"] = pctMatchBetween;

                summary["BetweenAppraisersRefInspection"] = totalInspected;
                summary["BetweenAppraisersRefMatch"] = totalMatchBetweenAppraisersAndRef;
                summary["BetweenAppraisersRefPct"] = pctMatchBetweenAndRef;

                for (int o = 0; o < operators; o++)
                {
                    string appName = appraisers[o];
                    int selfMatchCount = 0;
                    int selfMatchWithRefCount = 0;

                    int goodCorrect = 0;
                    int badCorrect = 0;
                    int miss = 0;
                    int falseAlarms = 0;

                    for (int p = 0; p < parts; p++)
                    {
                        var row = dataTable.Rows[p];
                        int refVal = Convert.ToInt32(row["Reference"]);

                        bool selfAgreed = true;
                        int appFirstVal = -1;

                        for (int t = 1; t <= trials; t++)
                        {
                            string colName = $"{appName}_Trial {t}";
                            int val = Convert.ToInt32(row[colName]);
                            if (appFirstVal == -1)
                            {
                                appFirstVal = val;
                            }
                            else if (val != appFirstVal)
                            {
                                selfAgreed = false;
                            }

                            if (refVal == 1 && val == 1) goodCorrect++;
                            else if (refVal == 0 && val == 0) badCorrect++;
                            else if (refVal == 0 && val == 1) miss++;
                            else if (refVal == 1 && val == 0) falseAlarms++;
                        }

                        if (selfAgreed)
                        {
                            selfMatchCount++;
                            if (appFirstVal == refVal)
                            {
                                selfMatchWithRefCount++;
                            }
                        }
                    }

                    double selfMatchPct = totalInspected > 0 ? (double)selfMatchCount / totalInspected * 100.0 : 0.0;
                    double selfMatchWithRefPct = totalInspected > 0 ? (double)selfMatchWithRefCount / totalInspected * 100.0 : 0.0;

                    withinAppraiser.Add(new Dictionary<string, object>
                    {
                        { "Appraiser", appName },
                        { "Inspection", totalInspected },
                        { "Match", selfMatchCount },
                        { "Percent", selfMatchPct }
                    });

                    withinAppraiserRef.Add(new Dictionary<string, object>
                    {
                        { "Appraiser", appName },
                        { "Inspection", totalInspected },
                        { "Match", selfMatchWithRefCount },
                        { "Percent", selfMatchWithRefPct }
                    });

                    int grandTotal = goodCorrect + badCorrect + miss + falseAlarms;
                    double effectiveness = grandTotal > 0 ? (double)(goodCorrect + badCorrect) / grandTotal * 100.0 : 0.0;
                    
                    int totalBad = badCorrect + miss;
                    double missRate = totalBad > 0 ? (double)miss / totalBad * 100.0 : 0.0;

                    int totalGood = goodCorrect + falseAlarms;
                    double falseAlarmRate = totalGood > 0 ? (double)falseAlarms / totalGood * 100.0 : 0.0;

                    string effResult = effectiveness >= 100.0 ? "Acceptable" : (effectiveness >= 90.0 ? "Marginally Acceptable" : "Unacceptable");
                    string missResult = missRate == 0.0 ? "Acceptable" : (missRate < 5.0 ? "Marginally Acceptable" : "Unacceptable");
                    string falseAlarmResult = falseAlarmRate == 0.0 ? "Acceptable" : (falseAlarmRate <= 10.0 ? "Marginally Acceptable" : "Unacceptable");

                    effectivenessList.Add(new Dictionary<string, object>
                    {
                        { "Appraiser", appName },
                        { "GoodCorrect", goodCorrect },
                        { "BadCorrect", badCorrect },
                        { "TotalCorrect", goodCorrect + badCorrect },
                        { "Miss", miss },
                        { "FalseAlarms", falseAlarms },
                        { "GrandTotal", grandTotal },
                        { "Effectiveness", effectiveness },
                        { "MissRate", missRate },
                        { "FalseAlarmRate", falseAlarmRate },
                        { "EffectivenessResult", effResult },
                        { "MissResult", missResult },
                        { "FalseAlarmResult", falseAlarmResult }
                    });

                    int n_total = parts * trials;
                    int k_00 = badCorrect;
                    int k_01 = falseAlarms;
                    int k_10 = miss;
                    int k_11 = goodCorrect;

                    double po = n_total > 0 ? (double)(k_00 + k_11) / n_total : 0.0;
                    double pA0 = n_total > 0 ? (double)(k_00 + k_01) / n_total : 0.0;
                    double pA1 = n_total > 0 ? (double)(k_10 + k_11) / n_total : 0.0;
                    double pB0 = n_total > 0 ? (double)(k_00 + k_10) / n_total : 0.0;
                    double pB1 = n_total > 0 ? (double)(k_01 + k_11) / n_total : 0.0;
                    double pe = (pA0 * pB0) + (pA1 * pB1);

                    double kappa = pe < 1.0 ? (po - pe) / (1.0 - pe) : 1.0;
                    string kappaResult = kappa >= 0.75 ? "Acceptable" : (kappa >= 0.40 ? "Marginally Acceptable" : "Unacceptable");

                    kappaRef.Add(new Dictionary<string, object>
                    {
                        { "Between", $"{appName} - Reference" },
                        { "Kappa", kappa },
                        { "Result", kappaResult }
                    });
                }

                for (int i = 0; i < operators; i++)
                {
                    for (int j = i + 1; j < operators; j++)
                    {
                        string appName1 = appraisers[i];
                        string appName2 = appraisers[j];

                        int k_00 = 0;
                        int k_01 = 0;
                        int k_10 = 0;
                        int k_11 = 0;

                        for (int p = 0; p < parts; p++)
                        {
                            var row = dataTable.Rows[p];
                            for (int t = 1; t <= trials; t++)
                            {
                                int val1 = Convert.ToInt32(row[$"{appName1}_Trial {t}"]);
                                int val2 = Convert.ToInt32(row[$"{appName2}_Trial {t}"]);

                                if (val1 == 0 && val2 == 0) k_00++;
                                else if (val1 == 0 && val2 == 1) k_01++;
                                else if (val1 == 1 && val2 == 0) k_10++;
                                else if (val1 == 1 && val2 == 1) k_11++;
                            }
                        }

                        int n_total = parts * trials;
                        double po = n_total > 0 ? (double)(k_00 + k_11) / n_total : 0.0;
                        double pA0 = n_total > 0 ? (double)(k_00 + k_01) / n_total : 0.0;
                        double pA1 = n_total > 0 ? (double)(k_10 + k_11) / n_total : 0.0;
                        double pB0 = n_total > 0 ? (double)(k_00 + k_10) / n_total : 0.0;
                        double pB1 = n_total > 0 ? (double)(k_01 + k_11) / n_total : 0.0;
                        double pe = (pA0 * pB0) + (pA1 * pB1);

                        double kappa = pe < 1.0 ? (po - pe) / (1.0 - pe) : 1.0;
                        string kappaResult = kappa >= 0.75 ? "Acceptable" : (kappa >= 0.40 ? "Marginally Acceptable" : "Unacceptable");

                        kappaBetween.Add(new Dictionary<string, object>
                        {
                            { "Between", $"{appName1} - {appName2}" },
                            { "Kappa", kappa },
                            { "Result", kappaResult }
                        });
                    }
                }

                summary["WithinAppraiser"] = withinAppraiser;
                summary["WithinAppraiserRef"] = withinAppraiserRef;
                summary["KappaBetween"] = kappaBetween;
                summary["KappaRef"] = kappaRef;
                summary["EffectivenessList"] = effectivenessList;
            }
            else
            {
                List<double> operatorRangeAverages = new();
                List<double> allPartRanges = new();

                int totalObs = operators * parts * trials;

                // Compute Range, Median, and Mean for each operator; collect measurements
                double[,,] meas = new double[operators, parts, trials];
                for (int o = 1; o <= operators; o++)
                {
                    double rangeSumForOperator = 0;
                    for (int p = 0; p < parts; p++)
                    {
                        List<double> trialVals = new();
                        for (int t = 1; t <= trials; t++)
                        {
                            string colName = $"Setup #{o}_Trial {t}";
                            double v = Convert.ToDouble(dataTable.Rows[p][colName]);
                            trialVals.Add(v);
                            meas[o - 1, p, t - 1] = v;
                        }

                        double min = trialVals.Min();
                        double max = trialVals.Max();
                        double range = max - min;
                        dataTable.Rows[p][$"Setup #{o}_Range"] = Math.Round(range, 4);
                        rangeSumForOperator += range;
                        allPartRanges.Add(range);
                    }
                    operatorRangeAverages.Add(rangeSumForOperator / parts);

                    for (int t = 1; t <= trials; t++)
                    {
                        string trialCol = $"Setup #{o}_Trial {t}";
                        dataTable.Rows[parts][trialCol] = DBNull.Value;
                        dataTable.Rows[parts + 1][trialCol] = DBNull.Value;
                    }

                    List<double> rangeColValues = new();
                    for (int p = 0; p < parts; p++)
                        rangeColValues.Add(Convert.ToDouble(dataTable.Rows[p][$"Setup #{o}_Range"]));

                    double rangeMedian = rangeColValues.Count % 2 == 0
                        ? (rangeColValues[rangeColValues.Count / 2 - 1] + rangeColValues[rangeColValues.Count / 2]) / 2.0
                        : rangeColValues[rangeColValues.Count / 2];
                    double rangeMean = rangeColValues.Average();

                    dataTable.Rows[parts][$"Setup #{o}_Range"] = Math.Round(rangeMedian, 4);
                    dataTable.Rows[parts + 1][$"Setup #{o}_Range"] = Math.Round(rangeMean, 4);
                }

                double rBar = allPartRanges.Count > 0 ? allPartRanges.Average() : 0;
                summary["Range"] = rBar;

                if (studyType == "Gage R&R (Xbar-R)")
                {
                    // 1. Repeatability (EV) using standard d2 factor for trials
                    double K1 = 1.0 / MsaConstants.GetStandardD2(trials);
                    double sdRepeat = rBar * K1;
                    double varRepeat = sdRepeat * sdRepeat;

                    // Appraiser means and appraiser range Xbar_diff
                    double[] opMeans = new double[operators];
                    for (int o = 0; o < operators; o++)
                    {
                        double sum = 0;
                        for (int p = 0; p < parts; p++)
                            for (int t = 0; t < trials; t++)
                                sum += meas[o, p, t];
                        opMeans[o] = sum / (parts * trials);
                    }
                    double xBarDiff = opMeans.Max() - opMeans.Min();

                    // 2. Reproducibility (AV) using K2 = 1 / d2*(m = appraisers, g = 1)
                    double K2 = 1.0 / MsaConstants.GetD2Star(operators, 1);
                    double varReprod = Math.Max(0, Math.Pow(xBarDiff * K2, 2) - (varRepeat / (parts * trials)));
                    double sdReprod = Math.Sqrt(varReprod);

                    double varInteraction = 0.0;
                    double varGRR = varRepeat + varReprod;

                    // Part means and part range pR
                    double[] partMeans = new double[parts];
                    for (int p = 0; p < parts; p++)
                    {
                        double sum = 0;
                        for (int o = 0; o < operators; o++)
                            for (int t = 0; t < trials; t++)
                                sum += meas[o, p, t];
                        partMeans[p] = sum / (operators * trials);
                    }
                    double pR = partMeans.Max() - partMeans.Min();

                    // 3. Part Variation (PV) using K3 = 1 / d2*(m = parts, g = 1)
                    double K3 = 1.0 / MsaConstants.GetD2Star(parts, 1);
                    double varPart = Math.Pow(pR * K3, 2);

                    double varTotal = varGRR + varPart;

                    summary["VarRepeat"] = varRepeat;
                    summary["VarReprod"] = varReprod;
                    summary["VarInteraction"] = varInteraction;
                    summary["VarGRR"] = varGRR;
                    summary["VarPart"] = varPart;
                    summary["VarTotal"] = varTotal;
                }
                else // Gage R&R (ANOVA)
                {
                    // 1. Calculate cell means and grand average
                    double grandMean = 0;
                    double[] opMeans = new double[operators];
                    double[] partMeans = new double[parts];
                    double[,] opPartMeans = new double[operators, parts];

                    double sumTotal = 0;
                    for (int o = 0; o < operators; o++)
                    {
                        for (int p = 0; p < parts; p++)
                        {
                            double sumCell = 0;
                            for (int t = 0; t < trials; t++)
                            {
                                sumCell += meas[o, p, t];
                            }
                            opPartMeans[o, p] = sumCell / trials;
                            sumTotal += sumCell;
                            opMeans[o] += opPartMeans[o, p] * trials;
                            partMeans[p] += opPartMeans[o, p] * trials;
                        }
                    }
                    grandMean = sumTotal / totalObs;
                    for (int o = 0; o < operators; o++) opMeans[o] /= (parts * trials);
                    for (int p = 0; p < parts; p++) partMeans[p] /= (operators * trials);

                    // 2. Sum of Squares (SS)
                    double TSS = 0;
                    for (int o = 0; o < operators; o++)
                        for (int p = 0; p < parts; p++)
                            for (int t = 0; t < trials; t++)
                                TSS += Math.Pow(meas[o, p, t] - grandMean, 2);

                    double SS_op = 0;
                    for (int o = 0; o < operators; o++)
                        SS_op += (parts * trials) * Math.Pow(opMeans[o] - grandMean, 2);

                    double SS_part = 0;
                    for (int p = 0; p < parts; p++)
                        SS_part += (operators * trials) * Math.Pow(partMeans[p] - grandMean, 2);

                    double SS_interaction = 0;
                    for (int o = 0; o < operators; o++)
                        for (int p = 0; p < parts; p++)
                            SS_interaction += trials * Math.Pow(opPartMeans[o, p] - opMeans[o] - partMeans[p] + grandMean, 2);

                    double SS_equipment = TSS - SS_op - SS_part - SS_interaction;

                    // 3. Degrees of Freedom (DF)
                    double df_op = operators - 1;
                    double df_part = parts - 1;
                    double df_interaction = (operators - 1) * (parts - 1);
                    double df_equipment = operators * parts * (trials - 1);

                    // 4. Mean Squares (MS)
                    double MS_op = df_op > 0 ? SS_op / df_op : 0;
                    double MS_part = df_part > 0 ? SS_part / df_part : 0;
                    double MS_interaction = df_interaction > 0 ? SS_interaction / df_interaction : 0;
                    double MS_equipment = df_equipment > 0 ? SS_equipment / df_equipment : 0;

                    // 5. Test interaction significance at alpha = 0.05
                    double F_interaction = MS_equipment > 0 ? MS_interaction / MS_equipment : 0;
                    double pValue_interaction = MsaConstants.F_Probability(F_interaction, df_interaction, df_equipment);

                    double varRepeat, varReprod, varInteraction, varPart;

                    if (pValue_interaction >= 0.05) // Not significant, pool interaction
                    {
                        double SS_pooled = SS_equipment + SS_interaction;
                        double df_pooled = df_equipment + df_interaction;
                        double MS_pooled = df_pooled > 0 ? SS_pooled / df_pooled : 0;

                        varRepeat = MS_pooled;
                        varInteraction = 0.0;
                        varReprod = Math.Max(0, (MS_op - MS_pooled) / (parts * trials));
                        varPart = Math.Max(0, (MS_part - MS_pooled) / (operators * trials));
                    }
                    else // Significant, keep interaction
                    {
                        varRepeat = MS_equipment;
                        varInteraction = Math.Max(0, (MS_interaction - MS_equipment) / trials);
                        varReprod = Math.Max(0, (MS_op - MS_interaction) / (parts * trials));
                        varPart = Math.Max(0, (MS_part - MS_interaction) / (operators * trials));
                    }

                    double varGRR = varRepeat + varReprod + varInteraction;
                    double varTotal = varGRR + varPart;

                    summary["VarRepeat"] = varRepeat;
                    summary["VarReprod"] = varReprod;
                    summary["VarOperator"] = varReprod; // Operator variance component is varReprod
                    summary["VarInteraction"] = varInteraction;
                    summary["VarGRR"] = varGRR;
                    summary["VarPart"] = varPart;
                    summary["VarTotal"] = varTotal;

                    // Build ANOVA Table rows for display
                    var anovaRowsWith = new List<AnovaRowItem>();
                    {
                        double F_op = MS_interaction > 0 ? MS_op / MS_interaction : 0;
                        double pValue_op = MsaConstants.F_Probability(F_op, df_op, df_interaction);

                        double F_part = MS_interaction > 0 ? MS_part / MS_interaction : 0;
                        double pValue_part = MsaConstants.F_Probability(F_part, df_part, df_interaction);

                        anovaRowsWith.Add(new AnovaRowItem { Source = "Part", DF = (int)df_part, SS = SS_part, MS = MS_part, F = $"{F_part:F3}", P = $"{pValue_part:F3}" });
                        anovaRowsWith.Add(new AnovaRowItem { Source = "Operator", DF = (int)df_op, SS = SS_op, MS = MS_op, F = $"{F_op:F3}", P = $"{pValue_op:F3}" });
                        anovaRowsWith.Add(new AnovaRowItem { Source = "Part * Operator", DF = (int)df_interaction, SS = SS_interaction, MS = MS_interaction, F = $"{F_interaction:F3}", P = $"{pValue_interaction:F3}" });
                        anovaRowsWith.Add(new AnovaRowItem { Source = "Repeatability", DF = (int)df_equipment, SS = SS_equipment, MS = MS_equipment, F = "", P = "" });
                        anovaRowsWith.Add(new AnovaRowItem { Source = "Total", DF = (int)(totalObs - 1), SS = TSS, MS = 0, F = "", P = "" });
                    }
                    summary["AnovaRowsWith"] = anovaRowsWith;

                    var anovaRowsWithout = new List<AnovaRowItem>();
                    {
                        double SS_pooled = SS_equipment + SS_interaction;
                        double df_pooled = df_equipment + df_interaction;
                        double MS_pooled = df_pooled > 0 ? SS_pooled / df_pooled : 0;

                        double F_op = MS_pooled > 0 ? MS_op / MS_pooled : 0;
                        double pValue_op = MsaConstants.F_Probability(F_op, df_op, df_pooled);

                        double F_part = MS_pooled > 0 ? MS_part / MS_pooled : 0;
                        double pValue_part = MsaConstants.F_Probability(F_part, df_part, df_pooled);

                        anovaRowsWithout.Add(new AnovaRowItem { Source = "Part", DF = (int)df_part, SS = SS_part, MS = MS_part, F = $"{F_part:F3}", P = $"{pValue_part:F3}" });
                        anovaRowsWithout.Add(new AnovaRowItem { Source = "Operator", DF = (int)df_op, SS = SS_op, MS = MS_op, F = $"{F_op:F3}", P = $"{pValue_op:F3}" });
                        anovaRowsWithout.Add(new AnovaRowItem { Source = "Repeatability", DF = (int)df_pooled, SS = SS_pooled, MS = MS_pooled, F = "", P = "" });
                        anovaRowsWithout.Add(new AnovaRowItem { Source = "Total", DF = (int)(totalObs - 1), SS = TSS, MS = 0, F = "", P = "" });
                    }
                    summary["AnovaRowsWithout"] = anovaRowsWithout;
                    summary["pValue_interaction"] = pValue_interaction;
                }
            }

            return summary;
        }

        private static double StudentT_CDF(double t, double df)
        {
            if (t == 0) return 0.5;
            double absT = Math.Abs(t);
            double x = df / (df + absT * absT);
            double p = IncompleteBeta(x, df / 2.0, 0.5);
            double cdf = t > 0 ? 1.0 - 0.5 * p : 0.5 * p;
            return cdf;
        }

        public static double GetCriticalT(double df, double probability = 0.975)
        {
            double low = 0;
            double high = 100;
            double mid = 0;
            for (int i = 0; i < 100; i++)
            {
                mid = (low + high) / 2.0;
                double p = StudentT_CDF(mid, df);
                if (p < probability)
                    low = mid;
                else
                    high = mid;
                if (high - low < 1e-6) break;
            }
            return mid;
        }

        private static double IncompleteBeta(double x, double a, double b)
        {
            if (x < 0 || x > 1) return 0;
            if (x > (a + 1.0) / (a + b + 2.0))
            {
                return 1.0 - IncompleteBeta(1.0 - x, b, a);
            }

            double eps = 1e-15;
            double am = 1.0;
            double bm = 1.0;
            double az = 1.0;
            double qab = a + b;
            double qap = a + 1.0;
            double qam = a - 1.0;
            double bz = 1.0 - qab * x / qap;

            for (int m = 1; m <= 100; m++)
            {
                double tem = 2 * m;
                double d = m * (b - m) * x / ((qam + tem) * (a + tem));
                double ap = az + d * am;
                double bp = bz + d * bm;
                d = -(a + m) * (qab + m) * x / ((a + tem) * (qap + tem));
                double app = ap + d * az;
                double bpp = bp + d * bz;
                am = ap / bpp;
                bm = bp / bpp;
                az = app / bpp;
                bz = 1.0;
                if (Math.Abs(app - az) < eps * Math.Abs(az)) break;
            }

            double front = Math.Exp(GammaLn(a + b) - GammaLn(a) - GammaLn(b) + a * Math.Log(x) + b * Math.Log(1.0 - x)) / a;
            return front * az;
        }

        private static double GammaLn(double z)
        {
            double[] coef = { 76.18009172947146, -86.50532032941677, 24.01409824083091, -1.231739572450155, 0.1208650973866179e-2, -0.5395239384953e-5 };
            double x = z;
            double y = z;
            double tmp = x + 5.5;
            tmp -= (x + 0.5) * Math.Log(tmp);
            double ser = 1.000000000190015;
            for (int j = 0; j <= 5; j++)
            {
                y += 1.0;
                ser += coef[j] / y;
            }
            return -tmp + Math.Log(2.5066282746310005 * ser / x);
        }
    }
}
