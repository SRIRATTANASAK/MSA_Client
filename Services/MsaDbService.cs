using System;
using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;
using Npgsql;
using Dapper;
using MSA_Client.Config;
using MSA_Client.Models;

namespace MSA_Client.Services
{
    public static class MsaDbService
    {
        public static async Task SaveStudyAsync(
            string studyType,
            DataTable dataTable,
            Machine machine,
            Process process,
            Parameter parameter,
            User user,
            int nextDueMonths,
            DateTime nextDueDate,
            List<string> operatorNames,
            int? opCount,
            int? partCount,
            int? trialCount,
            string summaryJson,
            string? comments)
        {
            Guid studyId = Guid.NewGuid();
            string studyTypeDb = studyType switch
            {
                "Gage R&R (Xbar-R)" => "GRR_XBAR_R",
                "Gage R&R (ANOVA)" => "GRR_ANOVA",
                "Attribute Agreement" => "ATTRIBUTE",
                "Linearity & Bias Study" => "LINEARITY_BIAS",
                "Stability Study" => "STABILITY",
                _ => "GRR_XBAR_R"
            };

            await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
            await conn.OpenAsync();

            using var tx = await conn.BeginTransactionAsync();
            try
            {
                // Create study record
                await conn.ExecuteAsync(
                    @"insert into msa.studies (
                        study_id, machine_id, process_id, parameter_id, study_type, 
                        status, created_by, created_date, next_due_months, next_due_date,
                        operators_count, parts_count, trials_count, result_summary, comments
                    ) values (
                        @studyId, @machineId, @processId, @parameterId, @studyTypeDb,
                        'PENDING', @createdBy, NOW(), @nextDueMonths, @nextDueDate,
                        @opCount, @partCount, @trialCount, cast(@summaryJson as jsonb), @comments
                    )",
                    new
                    {
                        studyId,
                        machineId = machine.MachineId,
                        processId = process.ProcessId,
                        parameterId = parameter.ParameterId,
                        studyTypeDb,
                        createdBy = user.Username,
                        nextDueMonths,
                        nextDueDate,
                        opCount,
                        partCount,
                        trialCount,
                        summaryJson,
                        comments
                    }, tx);

                // Insert measurements / stability values
                if (studyType == "Stability Study")
                {
                    int n = trialCount ?? 5;
                    foreach (DataRow row in dataTable.Rows)
                    {
                        if (row["Subgroup_No"] == DBNull.Value) continue;

                        int subgroupNo = Convert.ToInt32(row["Subgroup_No"]);
                        DateTime sampleTime = Convert.ToDateTime(row["Sample_Time"]);
                        string? subgroupComment = (dataTable.Columns.Contains("Comment") && row["Comment"] != DBNull.Value) ? row["Comment"].ToString() : null;

                        for (int t = 1; t <= n; t++)
                        {
                            string colName = $"Trial {t}";
                            if (dataTable.Columns.Contains(colName) && row[colName] != DBNull.Value && !string.IsNullOrEmpty(row[colName].ToString()))
                            {
                                if (double.TryParse(row[colName].ToString(), out double val))
                                {
                                    double? clX = (dataTable.Columns.Contains("CL_X") && row["CL_X"] != DBNull.Value) ? Convert.ToDouble(row["CL_X"]) : null;
                                    double? uclX = (dataTable.Columns.Contains("UCL_X") && row["UCL_X"] != DBNull.Value) ? Convert.ToDouble(row["UCL_X"]) : null;
                                    double? lclX = (dataTable.Columns.Contains("LCL_X") && row["LCL_X"] != DBNull.Value) ? Convert.ToDouble(row["LCL_X"]) : null;
                                    double? clR = (dataTable.Columns.Contains("CL_R") && row["CL_R"] != DBNull.Value) ? Convert.ToDouble(row["CL_R"]) : null;
                                    double? uclR = (dataTable.Columns.Contains("UCL_R") && row["UCL_R"] != DBNull.Value) ? Convert.ToDouble(row["UCL_R"]) : null;
                                    double? lclR = (dataTable.Columns.Contains("LCL_R") && row["LCL_R"] != DBNull.Value) ? Convert.ToDouble(row["LCL_R"]) : null;

                                    await conn.ExecuteAsync(
                                        @"insert into msa.study_stability_data (
                                            stability_id, study_id, sample_time, subgroup_no, measured_value,
                                            cl_x, ucl_x, lcl_x, cl_r, ucl_r, lcl_r, trial_no, comment
                                        ) values (
                                            @id, @studyId, @sampleTime, @subgroupNo, @measuredValue,
                                            @clX, @uclX, @lclX, @clR, @uclR, @lclR, @trialNo, @comment
                                        )",
                                        new
                                        {
                                            id = Guid.NewGuid(),
                                            studyId,
                                            sampleTime,
                                            subgroupNo,
                                            measuredValue = val,
                                            clX, uclX, lclX, clR, uclR, lclR,
                                            trialNo = t,
                                            comment = subgroupComment
                                        }, tx);
                                }
                            }
                        }
                    }
                }
                else if (studyType == "Linearity & Bias Study")
                {
                    int trialsVal = trialCount ?? 1;
                    int partsVal = partCount ?? 1;

                    for (int p = 1; p <= partsVal; p++)
                    {
                        string colName = $"{p}";
                        double refVal = Convert.ToDouble(dataTable.Rows[trialsVal + 1][colName]);

                        for (int t = 0; t < trialsVal; t++)
                        {
                            double measuredValue = Convert.ToDouble(dataTable.Rows[t][colName]);

                            await conn.ExecuteAsync(
                                @"insert into msa.study_measurements (
                                    measurement_id, study_id, operator_name, part_no, trial_no, reference_value, measured_value
                                ) values (
                                    @id, @studyId, null, @p, @trialNo, @refVal, @measuredValue
                                )",
                                new
                                {
                                    id = Guid.NewGuid(),
                                    studyId,
                                    p,
                                    trialNo = t + 1,
                                    refVal,
                                    measuredValue
                                }, tx);
                        }
                    }
                }
                else if (studyType == "Attribute Agreement")
                {
                    int operatorsVal = opCount ?? 1;
                    int partsVal = partCount ?? 1;
                    int trialsVal = trialCount ?? 1;

                    for (int o = 1; o <= operatorsVal; o++)
                    {
                        string opName = (o - 1 < operatorNames.Count) ? operatorNames[o - 1] : $"Operator {o}";
                        for (int p = 1; p <= partsVal; p++)
                        {
                            var row = dataTable.Rows[p - 1];
                            double refVal = 0.0;
                            if (dataTable.Columns.Contains("Reference") && row["Reference"] != DBNull.Value)
                            {
                                refVal = Convert.ToDouble(row["Reference"]);
                            }

                            for (int t = 1; t <= trialsVal; t++)
                            {
                                string colName = $"{opName}_Trial {t}";
                                double measuredValue = 0.0;
                                if (dataTable.Columns.Contains(colName) && row[colName] != DBNull.Value)
                                {
                                    measuredValue = Convert.ToDouble(row[colName]);
                                }

                                await conn.ExecuteAsync(
                                    @"insert into msa.study_measurements (
                                        measurement_id, study_id, operator_name, part_no, trial_no, reference_value, measured_value
                                    ) values (
                                        @id, @studyId, @opName, @p, @t, @refVal, @measuredValue
                                    )",
                                    new
                                    {
                                        id = Guid.NewGuid(),
                                        studyId,
                                        opName,
                                        p,
                                        t,
                                        refVal,
                                        measuredValue
                                    }, tx);
                            }
                        }
                    }
                }
                else // GRR
                {
                    int operatorsVal = opCount ?? 1;
                    int partsVal = partCount ?? 1;
                    int trialsVal = trialCount ?? 1;

                    for (int o = 1; o <= operatorsVal; o++)
                    {
                        string opName = (o - 1 < operatorNames.Count) ? operatorNames[o - 1] : $"Operator {o}";
                        for (int p = 1; p <= partsVal; p++)
                        {
                            for (int t = 1; t <= trialsVal; t++)
                            {
                                string colName = $"Setup #{o}_Trial {t}";
                                double measuredValue = Convert.ToDouble(dataTable.Rows[p - 1][colName]);

                                await conn.ExecuteAsync(
                                    @"insert into msa.study_measurements (
                                        measurement_id, study_id, operator_name, part_no, trial_no, reference_value, measured_value
                                    ) values (
                                        @id, @studyId, @opName, @p, @t, 0.0, @measuredValue
                                    )",
                                    new
                                    {
                                        id = Guid.NewGuid(),
                                        studyId,
                                        opName,
                                        p,
                                        t,
                                        measuredValue
                                    }, tx);
                            }
                        }
                    }
                }

                await tx.CommitAsync();
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }
    }
}
