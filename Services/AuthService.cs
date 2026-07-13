using Dapper;
using MSA_Client.Config;
using MSA_Client.Models;
using Npgsql;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BCrypt.Net;

namespace MSA_Client.Services;

public class AuthService
{
    // =========================
    // Helpers
    // =========================

    private static string? NormalizeKeyword(string? keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword)) return null;
        return keyword.Trim();
    }

    private static string? NormalizeActive(string? active)
    {
        if (string.IsNullOrWhiteSpace(active)) return null;
        active = active.Trim().ToUpperInvariant();
        return active switch
        {
            "ACTIVE" => "ACTIVE",
            "INACTIVE" => "INACTIVE",
            "ALL" => null,
            _ => null
        };
    }

    private static object BuildKwParam(string? keyword)
        => new { kw = $"%{keyword}%" };

    private static object BuildKwParam(string? keyword, Guid id)
        => new { kw = $"%{keyword}%", id };

    private static object BuildKwParam(string? keyword, Guid id1, Guid id2)
        => new { kw = $"%{keyword}%", id1, id2 };

    // =========================
    // USER / LOGIN
    // =========================

    public async Task<User?> GetUserAsync(string username)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        return await conn.QuerySingleOrDefaultAsync<User>(
            @"select 
                user_id as UserId,
                username,
                email,
                password_hash as PasswordHash,
                role,
                is_active as IsActive,
                must_change_password as MustChangePassword
              from msa.users
              where username = @username",
            new { username });
    }


    public bool VerifyPassword(string inputPassword, string storedHash)
        => BCrypt.Net.BCrypt.Verify(inputPassword, storedHash);

    public async Task<bool> CreateResetTokenAsync(string email, string token, DateTime expire)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var rows = await conn.ExecuteAsync(
            @"update msa.users
              set reset_token = @token,
                  reset_token_expire = @expire
              where email = @email",
            new { email, token, expire });

        return rows > 0;
    }

    public async Task<bool> ResetPasswordAsync(string token, string passwordHash)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var rows = await conn.ExecuteAsync(
            @"update msa.users
              set password_hash = @passwordHash,
                  must_change_password = false,
                  reset_token = null,
                  reset_token_expire = null
              where reset_token = @token
                and reset_token_expire > now()",
            new { token, passwordHash });

        return rows > 0;
    }

    public async Task ChangePasswordAfterLoginAsync(Guid userId, string newPasswordHash)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"update msa.users
              set password_hash = @newPasswordHash,
                  must_change_password = false
              where user_id = @userId",
            new { userId, newPasswordHash });
    }

    // --- User Management ---

    public async Task<List<User>> SearchUsersAsync(string? keyword, string? role)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        keyword = NormalizeKeyword(keyword);
        role = string.IsNullOrWhiteSpace(role) ? null : role.Trim().ToUpperInvariant();
        if (role == "ALL") role = null;

        var sql = @"
            select user_id as UserId,
                   username,
                   email,
                   role,
                   is_active as IsActive,
                   must_change_password as MustChangePassword
            from msa.users
            where 1=1
        ";

        var param = new DynamicParameters();

        if (keyword != null)
        {
            sql += @" and (
                        lower(username) like lower(@kw)
                     or lower(coalesce(email,'')) like lower(@kw)
                     )";
            param.Add("kw", $"%{keyword}%");
        }

        if (!string.IsNullOrWhiteSpace(role))
        {
            sql += " and role = @role";
            param.Add("role", role);
        }

        sql += " order by username";

        var users = await conn.QueryAsync<User>(sql, param);
        return users.ToList();
    }

    public async Task<List<User>> GetAllUsersAsync()
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var users = await conn.QueryAsync<User>(
            @"select user_id as UserId,
                     username,
                     email,
                     role,
                     is_active as IsActive,
                     must_change_password as MustChangePassword
              from msa.users
              order by username");

        return users.ToList();
    }

    public async Task<bool> IsUsernameExistsAsync(string username, Guid? excludeUserId = null)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var sql = @"select count(1)
                    from msa.users
                    where lower(username) = lower(@username)";

        if (excludeUserId.HasValue)
            sql += " and user_id <> @excludeUserId";

        var count = await conn.ExecuteScalarAsync<int>(sql, new { username, excludeUserId });
        return count > 0;
    }

    public async Task CreateUserAsync(User user, string passwordHash)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"insert into msa.users
              (user_id, username, email, role, is_active, password_hash, must_change_password)
              values
              (@UserId, @Username, @Email, @Role, true, @PasswordHash, true)",
            new
            {
                user.UserId,
                user.Username,
                user.Email,
                user.Role,
                PasswordHash = passwordHash
            });
    }

    public async Task UpdateUserAsync(User user)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"update msa.users
              set email = @Email,
                  role = @Role
              where user_id = @UserId",
            user);
    }

    public async Task ToggleUserActiveAsync(Guid userId, bool isActive)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"update msa.users
              set is_active = @isActive
              where user_id = @userId",
            new { userId, isActive });
    }

    public async Task ResetUserPasswordAsync(Guid userId, string passwordHash)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"update msa.users
              set password_hash = @passwordHash,
                  must_change_password = true
              where user_id = @userId",
            new { userId, passwordHash });
    }

    public async Task DeleteUserAsync(Guid userId)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"delete from msa.users
              where user_id = @userId",
            new { userId });
    }


    // =========================
    // MACHINE MASTER
    // =========================

    public async Task<List<Machine>> GetAllMachinesAsync()
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var machines = await conn.QueryAsync<Machine>(
            @"select m.machine_id as MachineId,
                     m.machine_code as MachineCode,
                     m.machine_name as MachineName,
                     m.machine_type as MachineType,
                     m.location,
                     m.is_active as IsActive,
                     cn.is_variable as IsVariable
              from msa.machines m
              left join msa.control_numbers cn on cn.machine_id = m.machine_id
              order by m.machine_code");

        return machines.ToList();
    }

    public async Task<List<Machine>> SearchMachinesAsync(string? keyword, string? active)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        keyword = NormalizeKeyword(keyword);
        active = NormalizeActive(active);

        var sql = @"
            select m.machine_id as MachineId,
                   m.machine_code as MachineCode,
                   m.machine_name as MachineName,
                   m.machine_type as MachineType,
                   m.location,
                   m.is_active as IsActive,
                   cn.is_variable as IsVariable
            from msa.machines m
            left join msa.control_numbers cn on cn.machine_id = m.machine_id
            where 1=1
        ";

        var param = new DynamicParameters();

        if (keyword != null)
        {
            sql += @" and (
                        lower(m.machine_code) like lower(@kw)
                     or lower(m.machine_name) like lower(@kw)
                     )";
            param.Add("kw", $"%{keyword}%");
        }

        if (active == "ACTIVE") sql += " and m.is_active = true";
        else if (active == "INACTIVE") sql += " and m.is_active = false";

        sql += " order by m.machine_code";

        var machines = await conn.QueryAsync<Machine>(sql, param);
        return machines.ToList();
    }

    public async Task<List<Machine>> GetMachinesByDataTypeAsync(bool isVariable)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var machines = await conn.QueryAsync<Machine>(
            @"select m.machine_id as MachineId,
                     m.machine_code as MachineCode,
                     m.machine_name as MachineName,
                     m.machine_type as MachineType,
                     m.location,
                     m.is_active as IsActive,
                     cn.is_variable as IsVariable
              from msa.machines m
              join msa.control_numbers cn on cn.machine_id = m.machine_id
              where cn.is_variable = @isVariable and m.is_active = true
              order by m.machine_code",
            new { isVariable });

        return machines.ToList();
    }

    public async Task<bool> IsMachineCodeExistsAsync(string machineCode, Guid? excludeMachineId = null)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var sql = @"select count(1)
                    from msa.machines
                    where lower(machine_code) = lower(@machineCode)";

        if (excludeMachineId.HasValue)
            sql += " and machine_id <> @excludeMachineId";

        var count = await conn.ExecuteScalarAsync<int>(sql, new { machineCode, excludeMachineId });
        return count > 0;
    }
    public async Task<List<ControlNumber>> GetControlsByMachineAsync(Guid machineId, User currentUser)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        if (currentUser.Role == "ADMIN")
        {
            var data = await conn.QueryAsync<ControlNumber>(
                @"SELECT control_id AS ControlId,
                      machine_id AS MachineId,
                      control_no AS ControlNo,
                      description,
                      is_active AS IsActive,
                      is_variable AS IsVariable
               FROM msa.control_numbers
               WHERE machine_id = @machineId
                 AND is_active = true
               ORDER BY control_no",
                new { machineId });

            return data.ToList();
        }
        else
        {
            var data = await conn.QueryAsync<ControlNumber>(
                @"SELECT DISTINCT cn.control_id AS ControlId,
                      cn.machine_id AS MachineId,
                      cn.control_no AS ControlNo,
                      cn.description,
                      cn.is_active AS IsActive,
                      cn.is_variable AS IsVariable
               FROM msa.control_numbers cn
               INNER JOIN msa.control_process_parameters cpp ON cn.control_id = cpp.control_id
               INNER JOIN msa.user_process_permission upp ON cpp.process_id = upp.process_id
               WHERE cn.machine_id = @machineId
                 AND cn.is_active = true
                 AND upp.user_id = @userId
                 AND upp.can_view = true
               ORDER BY cn.control_no",
                new { machineId, userId = currentUser.UserId });

            return data.ToList();
        }
    }
    public async Task CreateMachineAsync(Machine machine)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        await conn.OpenAsync();

        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            // 1) Insert machine
            await conn.ExecuteAsync(
                @"insert into msa.machines
              (machine_id, machine_code, machine_name, machine_type, location, is_active)
              values
              (@MachineId, @MachineCode, @MachineName, @MachineType, @Location, true)",
                machine, tx);

            // 2) Auto insert control_numbers (1 machine = 1 control)
            await conn.ExecuteAsync(
                @"insert into msa.control_numbers
              (control_id, machine_id, control_no, description, is_active, is_variable)
              values
              (@ControlId, @MachineId, @ControlNo, @Description, true, @IsVariable)",
                new
                {
                    ControlId = Guid.NewGuid(),
                    MachineId = machine.MachineId,
                    ControlNo = machine.MachineCode,
                    Description = machine.MachineName,
                    IsVariable = machine.IsVariable
                }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }


    public async Task UpdateMachineAsync(Machine machine)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            await conn.ExecuteAsync(
                @"update msa.machines
                  set machine_code = @MachineCode,
                      machine_name = @MachineName,
                      machine_type = @MachineType,
                      location = @Location
                  where machine_id = @MachineId",
                machine, tx);

            await conn.ExecuteAsync(
                @"update msa.control_numbers
                  set is_variable = @IsVariable
                  where machine_id = @MachineId",
                new { IsVariable = machine.IsVariable, machine.MachineId }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task ToggleMachineActiveAsync(Guid machineId, bool isActive)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            await conn.ExecuteAsync(
                @"update msa.machines
              set is_active = @isActive
              where machine_id = @machineId",
                new { machineId, isActive }, tx);

            await conn.ExecuteAsync(
                @"update msa.control_numbers
              set is_active = @isActive
              where machine_id = @machineId",
                new { machineId, isActive }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task<bool> IsMachineActiveByControlAsync(Guid controlId)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        // ใช้ QuerySingleOrDefaultAsync<bool?> เพื่อกันกรณี controlId ไม่พบแถว
        var active = await conn.QuerySingleOrDefaultAsync<bool?>(
            @"select m.is_active
          from msa.control_numbers cn
          join msa.machines m on m.machine_id = cn.machine_id
          where cn.control_id = @controlId",
            new { controlId });

        // ถ้าไม่พบ controlId ให้ถือว่าไม่ active (ปลอดภัยกว่า)
        return active == true;
    }



    // =========================
    // PROCESS MASTER
    // =========================

    public async Task<List<Process>> GetProcessesByMachineAsync(Guid machineId)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var data = await conn.QueryAsync<Process>(
            @"select process_id as ProcessId,
                 machine_id as MachineId,
                 process_code as ProcessCode,
                 process_name as ProcessName,
                 remark,
                 is_active as IsActive
          from msa.processes
          order by process_code");

        return data.ToList();
    }

    public async Task<List<Process>> SearchProcessesAsync(Guid machineId, string? keyword, string? active)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var sql = @"
        select process_id as ProcessId,
               machine_id as MachineId,
               process_code as ProcessCode,
               process_name as ProcessName,
               remark,
               is_active as IsActive
        from msa.processes
        where 1=1
    ";

        var param = new DynamicParameters();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            sql += @" and (
                    lower(process_code) like lower(@kw)
                 or lower(process_name) like lower(@kw)
                 )";
            param.Add("kw", $"%{keyword}%");
        }

        if (active == "ACTIVE") sql += " and is_active = true";
        else if (active == "INACTIVE") sql += " and is_active = false";

        sql += " order by process_code";

        return (await conn.QueryAsync<Process>(sql, param)).ToList();
    }

    public async Task<bool> IsProcessCodeExistsAsync(Guid machineId, string processCode, Guid? excludeProcessId = null)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var sql = @"select count(1)
                    from msa.processes
                    where machine_id = @machineId
                      and lower(process_code) = lower(@processCode)";

        if (excludeProcessId.HasValue)
            sql += " and process_id <> @excludeProcessId";

        var count = await conn.ExecuteScalarAsync<int>(sql, new { machineId, processCode, excludeProcessId });
        return count > 0;
    }

    public async Task CreateProcessAsync(Process p)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"insert into msa.processes
              (process_id, machine_id, process_code, process_name, remark, is_active)
              values
              (@ProcessId, @MachineId, @ProcessCode, @ProcessName, @Remark, true)",
            p);
    }

    public async Task UpdateProcessAsync(Process p)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"update msa.processes
              set process_code = @ProcessCode,
                  process_name = @ProcessName,
                  remark = @Remark
              where process_id = @ProcessId",
            p);
    }

    public async Task ToggleProcessActiveAsync(Guid processId, bool isActive)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"update msa.processes
              set is_active = @isActive
              where process_id = @processId",
            new { processId, isActive });
    }

    // =========================
    // PARAMETER MASTER
    // =========================

    public async Task<List<Parameter>> SearchParametersAsync(Guid processId, string? keyword, string? active)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var sql = @"
        select parameter_id as ParameterId,
               process_id as ProcessId,
               parameter_code as ParameterCode,
               parameter_name as ParameterName,
               measurement_unit as MeasurementUnit,
               remark,
               is_active as IsActive
        from msa.parameters
        where 1=1
    ";

        var param = new DynamicParameters();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            sql += @" and (
                    lower(parameter_code) like lower(@kw)
                 or lower(parameter_name) like lower(@kw)
                 )";
            param.Add("kw", $"%{keyword}%");
        }

        if (active == "ACTIVE") sql += " and is_active = true";
        else if (active == "INACTIVE") sql += " and is_active = false";

        sql += " order by parameter_code";

        return (await conn.QueryAsync<Parameter>(sql, param)).ToList();
    }


    public async Task<bool> IsParameterCodeExistsAsync(Guid processId, string parameterCode, Guid? excludeParameterId = null)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var sql = @"select count(1)
                    from msa.parameters
                    where process_id = @processId
                      and lower(parameter_code) = lower(@parameterCode)";

        if (excludeParameterId.HasValue)
            sql += " and parameter_id <> @excludeParameterId";

        var count = await conn.ExecuteScalarAsync<int>(sql, new { processId, parameterCode, excludeParameterId });
        return count > 0;
    }

    public async Task CreateParameterAsync(Parameter p)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"insert into msa.parameters
              (parameter_id, process_id, parameter_code, parameter_name, measurement_unit, remark, is_active)
              values
              (@ParameterId, @ProcessId, @ParameterCode, @ParameterName, @MeasurementUnit, @Remark, true)",
            p);
    }

    public async Task UpdateParameterAsync(Parameter p)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"update msa.parameters
              set parameter_code = @ParameterCode,
                  parameter_name = @ParameterName,
                  measurement_unit = @MeasurementUnit,
                  remark = @Remark
              where parameter_id = @ParameterId",
            p);
    }

    public async Task ToggleParameterActiveAsync(Guid parameterId, bool isActive)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"update msa.parameters
              set is_active = @isActive
              where parameter_id = @parameterId",
            new { parameterId, isActive });
    }

    // =========================
    // CONTROL NUMBER MASTER
    // =========================

    public async Task<List<ControlNumber>> SearchControlNumbersAsync(Guid machineId, string? keyword, string? active, User currentUser)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        keyword = NormalizeKeyword(keyword);
        active = NormalizeActive(active);

        string sql;
        var param = new DynamicParameters();
        param.Add("machineId", machineId);

        if (currentUser.Role == "ADMIN")
        {
            sql = @"
                select control_id as ControlId,
                       machine_id as MachineId,
                       control_no as ControlNo,
                       description,
                       is_active as IsActive
                from msa.control_numbers
                where machine_id = @machineId
            ";
        }
        else
        {
            sql = @"
                select distinct cn.control_id as ControlId,
                       cn.machine_id as MachineId,
                       cn.control_no as ControlNo,
                       cn.description,
                       cn.is_active as IsActive
                from msa.control_numbers cn
                inner join msa.control_process_parameters cpp on cn.control_id = cpp.control_id
                inner join msa.user_process_permission upp on cpp.process_id = upp.process_id
                where cn.machine_id = @machineId
                  and upp.user_id = @userId
                  and upp.can_view = true
            ";
            param.Add("userId", currentUser.UserId);
        }

        if (keyword != null)
        {
            if (currentUser.Role == "ADMIN")
            {
                sql += @" and (
                            lower(control_no) like lower(@kw)
                         or lower(coalesce(description,'')) like lower(@kw)
                         )";
            }
            else
            {
                sql += @" and (
                            lower(cn.control_no) like lower(@kw)
                         or lower(coalesce(cn.description,'')) like lower(@kw)
                         )";
            }
            param.Add("kw", $"%{keyword}%");
        }

        if (currentUser.Role == "ADMIN")
        {
            if (active == "ACTIVE") sql += " and is_active = true";
            else if (active == "INACTIVE") sql += " and is_active = false";
            sql += " order by control_no";
        }
        else
        {
            if (active == "ACTIVE") sql += " and cn.is_active = true";
            else if (active == "INACTIVE") sql += " and cn.is_active = false";
            sql += " order by cn.control_no";
        }

        var data = await conn.QueryAsync<ControlNumber>(sql, param);
        return data.ToList();
    }

    public async Task<bool> IsControlNoExistsAsync(Guid machineId, string controlNo, Guid? excludeControlId = null)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var sql = @"select count(1)
                    from msa.control_numbers
                    where machine_id = @machineId
                      and lower(control_no) = lower(@controlNo)";

        if (excludeControlId.HasValue)
            sql += " and control_id <> @excludeControlId";

        var count = await conn.ExecuteScalarAsync<int>(sql, new { machineId, controlNo, excludeControlId });
        return count > 0;
    }

    public async Task CreateControlNumberAsync(ControlNumber c)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"insert into msa.control_numbers
              (control_id, machine_id, control_no, description, is_active)
              values
              (@ControlId, @MachineId, @ControlNo, @Description, true)",
            c);
    }

    public async Task UpdateControlNumberAsync(ControlNumber c)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"update msa.control_numbers
              set control_no = @ControlNo,
                  description = @Description
              where control_id = @ControlId",
            c);
    }

    public async Task UpdateControlVariableTypeAsync(Guid controlId, bool isVariable)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"update msa.control_numbers
              set is_variable = @isVariable
              where control_id = @controlId",
            new { controlId, isVariable });
    }

    public async Task ToggleControlActiveAsync(Guid controlId, bool isActive)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"update msa.control_numbers
              set is_active = @isActive
              where control_id = @controlId",
            new { controlId, isActive });
    }

    // =========================
    // CONTROL ↔ PROCESS ↔ PARAMETER MAPPING
    // =========================

    public async Task<List<ControlProcessParameter>> GetMappingsAsync(Guid controlId)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var data = await conn.QueryAsync<ControlProcessParameter>(
            @"select 
            cpp.cpp_id as CppId,
            cpp.control_id as ControlId,
            cpp.process_id as ProcessId,
            cpp.parameter_id as ParameterId,
            cpp.perform_date as PerformDate,
            cpp.next_due_date as NextDueDate,
            cpp.next_due_date_grr as NextDueDateGrr,
            cpp.next_due_date_linearity as NextDueDateLinearity,
            cpp.next_due_date_stability as NextDueDateStability,
            cpp.next_due_date_attribute as NextDueDateAttribute,
            cpp.perform_date_grr as PerformDateGrr,
            cpp.perform_date_linearity as PerformDateLinearity,
            cpp.perform_date_stability as PerformDateStability,
            cpp.perform_date_attribute as PerformDateAttribute,
            cn.is_variable as IsVariable,
            cpp.is_active as IsActive,
            cn.control_no as ControlNo,
            pr.process_code as ProcessCode,
            pr.process_name as ProcessName,
            pa.parameter_code as ParameterCode,
            pa.parameter_name as ParameterName
          from msa.control_process_parameters cpp
          join msa.control_numbers cn on cn.control_id = cpp.control_id
          join msa.processes pr on pr.process_id = cpp.process_id
          join msa.parameters pa on pa.parameter_id = cpp.parameter_id
          where cpp.control_id = @controlId
          order by pr.process_code, pa.parameter_code",
            new { controlId });

        return data.ToList();
    }
    public async Task<List<Parameter>> GetParametersByControlAsync(Guid controlId)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var data = await conn.QueryAsync<Parameter>(
            @"select distinct   
               p.parameter_id as ParameterId,
               p.parameter_code as ParameterCode,
               p.parameter_name as ParameterName,
               p.measurement_unit as MeasurementUnit,
               p.remark,
               p.is_active as IsActive
          from msa.control_process_parameters cpp
          join msa.parameters p on p.parameter_id = cpp.parameter_id
          where cpp.control_id = @controlId
          order by p.parameter_code",
            new { controlId });

        return data.ToList();
    }

    
    public async Task<bool> MappingExistsAsync(Guid controlId, Guid processId, Guid parameterId)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var count = await conn.ExecuteScalarAsync<int>(
            @"select count(1)
              from msa.control_process_parameters
              where control_id = @controlId
                and process_id = @processId
                and parameter_id = @parameterId",
            new { controlId, processId, parameterId });

        return count > 0;
    }
    // =========================
    // CONTROL NUMBER MASTER
    // =========================

    public async Task AddMappingAsync(
        Guid controlId, 
        Guid processId, 
        Guid parameterId, 
        DateTime? performDate, 
        DateTime? nextDueDate,
        DateTime? nextDueDateGrr = null,
        DateTime? nextDueDateLinearity = null,
        DateTime? nextDueDateStability = null,
        DateTime? nextDueDateAttribute = null,
        DateTime? performDateGrr = null,
        DateTime? performDateLinearity = null,
        DateTime? performDateStability = null,
        DateTime? performDateAttribute = null)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"insert into msa.control_process_parameters
              (cpp_id, control_id, process_id, parameter_id, perform_date, next_due_date, is_active,
               next_due_date_grr, next_due_date_linearity, next_due_date_stability, next_due_date_attribute,
               perform_date_grr, perform_date_linearity, perform_date_stability, perform_date_attribute)
              values
              (@id, @controlId, @processId, @parameterId, @performDate, @nextDueDate, true,
               @nextDueDateGrr, @nextDueDateLinearity, @nextDueDateStability, @nextDueDateAttribute,
               @performDateGrr, @performDateLinearity, @performDateStability, @performDateAttribute)",
            new { 
                id = Guid.NewGuid(), 
                controlId, 
                processId, 
                parameterId,
                performDate,
                nextDueDate,
                nextDueDateGrr,
                nextDueDateLinearity,
                nextDueDateStability,
                nextDueDateAttribute,
                performDateGrr,
                performDateLinearity,
                performDateStability,
                performDateAttribute
            });
    }

    public async Task UpdateMappingAsync(
        Guid cppId, 
        Guid processId, 
        Guid parameterId, 
        DateTime? performDate, 
        DateTime? nextDueDate, 
        bool isActive,
        DateTime? nextDueDateGrr = null,
        DateTime? nextDueDateLinearity = null,
        DateTime? nextDueDateStability = null,
        DateTime? nextDueDateAttribute = null,
        DateTime? performDateGrr = null,
        DateTime? performDateLinearity = null,
        DateTime? performDateStability = null,
        DateTime? performDateAttribute = null)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"update msa.control_process_parameters
              set process_id = @processId,
                  parameter_id = @parameterId,
                  perform_date = @performDate,
                  next_due_date = @nextDueDate,
                  is_active = @isActive,
                  next_due_date_grr = @nextDueDateGrr,
                  next_due_date_linearity = @nextDueDateLinearity,
                  next_due_date_stability = @nextDueDateStability,
                  next_due_date_attribute = @nextDueDateAttribute,
                  perform_date_grr = @performDateGrr,
                  perform_date_linearity = @performDateLinearity,
                  perform_date_stability = @performDateStability,
                  perform_date_attribute = @performDateAttribute
              where cpp_id = @cppId",
            new { 
                cppId, 
                processId, 
                parameterId, 
                performDate, 
                nextDueDate, 
                isActive,
                nextDueDateGrr,
                nextDueDateLinearity,
                nextDueDateStability,
                nextDueDateAttribute,
                performDateGrr,
                performDateLinearity,
                performDateStability,
                performDateAttribute
            });
    }

    public async Task DeleteMappingAsync(Guid cppId)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"delete from msa.control_process_parameters
              where cpp_id = @cppId",
            new { cppId });
    }

    public async Task DeleteMachineAsync(Guid machineId)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            await conn.ExecuteAsync(
                @"delete from msa.control_process_parameters
                  where control_id in (select control_id from msa.control_numbers where machine_id = @machineId)",
                new { machineId }, tx);

            await conn.ExecuteAsync(
                @"delete from msa.control_numbers
                  where machine_id = @machineId",
                new { machineId }, tx);

            await conn.ExecuteAsync(
                @"delete from msa.machines
                  where machine_id = @machineId",
                new { machineId }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task DeleteProcessAsync(Guid processId)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            await conn.ExecuteAsync(
                @"delete from msa.control_process_parameters
                  where process_id = @processId",
                new { processId }, tx);

            await conn.ExecuteAsync(
                @"delete from msa.user_process_permission
                  where process_id = @processId",
                new { processId }, tx);

            await conn.ExecuteAsync(
                @"delete from msa.processes
                  where process_id = @processId",
                new { processId }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task DeleteParameterAsync(Guid parameterId)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            await conn.ExecuteAsync(
                @"delete from msa.control_process_parameters
                  where parameter_id = @parameterId",
                new { parameterId }, tx);

            await conn.ExecuteAsync(
                @"delete from msa.parameters
                  where parameter_id = @parameterId",
                new { parameterId }, tx);

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    public async Task AddControlMappingAuditAsync(
        string action,
        Guid controlId,
        Guid processId,
        Guid parameterId,
        Guid userId,
        string username)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        await conn.ExecuteAsync(
            @"insert into msa.control_mapping_audit
          (audit_id, action, control_id, process_id, parameter_id, user_id, username)
          values
          (@AuditId, @Action, @ControlId, @ProcessId, @ParameterId, @UserId, @Username)",
            new
            {
                AuditId = Guid.NewGuid(),
                Action = action,
                ControlId = controlId,
                ProcessId = processId,
                ParameterId = parameterId,
                UserId = userId,
                Username = username
            });
    }

    public async Task<bool> HasProcessPermissionAsync(Guid userId, Guid processId, string permissionType)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        // Sanitize column name (allow only can_view, can_edit, can_create)
        string col = permissionType switch
        {
            "can_view" => "can_view",
            "can_edit" => "can_edit",
            "can_create" => "can_create",
            _ => "can_view"
        };

        var sql = $@"
            select count(1) 
            from msa.user_process_permission 
            where user_id = @userId 
              and process_id = @processId 
              and {col} = true";

        var count = await conn.ExecuteScalarAsync<int>(sql, new { userId, processId });
        return count > 0;
    }

    public async Task<List<UserProcessPermission>> GetUserProcessPermissionsAsync(Guid userId)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);

        var sql = @"
            SELECT 
                p.process_id AS ProcessId,
                p.process_code AS ProcessCode,
                p.process_name AS ProcessName,
                COALESCE(upp.can_view, false) AS CanView,
                COALESCE(upp.can_create, false) AS CanCreate,
                COALESCE(upp.can_edit, false) AS CanEdit
            FROM msa.processes p
            LEFT JOIN msa.user_process_permission upp 
                ON p.process_id = upp.process_id 
               AND upp.user_id = @userId
            WHERE p.is_active = true
            ORDER BY p.process_code";

        var data = await conn.QueryAsync<UserProcessPermission>(sql, new { userId });
        return data.ToList();
    }

    public async Task SaveUserProcessPermissionsAsync(Guid userId, List<UserProcessPermission> permissions)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        await conn.OpenAsync();

        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            await conn.ExecuteAsync(
                "DELETE FROM msa.user_process_permission WHERE user_id = @userId",
                new { userId }, tx);

            foreach (var perm in permissions)
            {
                if (perm.CanView || perm.CanCreate || perm.CanEdit)
                {
                    await conn.ExecuteAsync(
                        @"INSERT INTO msa.user_process_permission (user_id, process_id, can_create, can_edit, can_view)
                          VALUES (@userId, @processId, @canCreate, @canEdit, @canView)",
                        new
                        {
                            userId,
                            processId = perm.ProcessId,
                            canCreate = perm.CanCreate,
                            canEdit = perm.CanEdit,
                            canView = perm.CanView
                        }, tx);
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

    public async Task ClearDatabaseTablesAsync(bool clearMachine, bool clearProcess, bool clearParameter, bool clearMapping)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        await conn.OpenAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            // 1) Delete studies if clearing Machine, Process, or Parameter
            if (clearMachine || clearProcess || clearParameter)
            {
                string filter = "";
                if (clearMachine) filter += "machine_id is not null";
                if (clearProcess) { if (filter != "") filter += " or "; filter += "process_id is not null"; }
                if (clearParameter) { if (filter != "") filter += " or "; filter += "parameter_id is not null"; }

                if (filter != "")
                {
                    // Since study_measurements, study_stability_data, and study_operators have CASCADE constraints or cascade delete can be triggered manually:
                    // Let's manually clean up child data of matching studies first.
                    var matchingStudyIds = await conn.QueryAsync<Guid>($"select study_id from msa.studies where {filter}", null, tx);
                    foreach (var sId in matchingStudyIds)
                    {
                        await conn.ExecuteAsync("delete from msa.study_measurements where study_id = @sId", new { sId }, tx);
                        await conn.ExecuteAsync("delete from msa.study_stability_data where study_id = @sId", new { sId }, tx);
                        await conn.ExecuteAsync("delete from msa.study_operators where study_id = @sId", new { sId }, tx);
                    }
                    await conn.ExecuteAsync($"delete from msa.studies where {filter}", null, tx);
                }
            }

            // 2) Control Process Parameters (Mapping)
            if (clearMapping || clearMachine || clearProcess || clearParameter)
            {
                string filter = "";
                if (clearMapping)
                {
                    filter = "1=1";
                }
                else
                {
                    if (clearMachine) filter += "control_id in (select control_id from msa.control_numbers)";
                    if (clearProcess) { if (filter != "") filter += " or "; filter += "process_id is not null"; }
                    if (clearParameter) { if (filter != "") filter += " or "; filter += "parameter_id is not null"; }
                }

                if (filter != "")
                {
                    await conn.ExecuteAsync($"delete from msa.control_process_parameters where {filter}", null, tx);
                }
            }

            // 3) Control Numbers & Machines
            if (clearMachine)
            {
                await conn.ExecuteAsync("delete from msa.control_numbers", null, tx);
                await conn.ExecuteAsync("delete from msa.machines", null, tx);
            }

            // 4) Processes
            if (clearProcess)
            {
                await conn.ExecuteAsync("delete from msa.user_process_permission", null, tx);
                await conn.ExecuteAsync("delete from msa.processes", null, tx);
            }

            // 5) Parameters
            if (clearParameter)
            {
                await conn.ExecuteAsync("delete from msa.parameters", null, tx);
            }

            await tx.CommitAsync();
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    // ==========================================
    // ✅ NEW CONTROL MAPPING DASHBOARD & SUMMARY METHODS
    // ==========================================

    public class ControlMappingKpis
    {
        public int Total { get; set; }
        public int Overdue { get; set; }
        public int DueSoon { get; set; }
        public int VariableCount { get; set; }
        public int AttributeCount { get; set; }
    }

    public async Task<ControlMappingKpis> GetControlMappingKpisAsync()
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        var sql = @"
            SELECT 
                COUNT(1) as Total,
                COUNT(CASE WHEN 
                    (next_due_date_grr < NOW()) OR 
                    (next_due_date_linearity < NOW()) OR 
                    (next_due_date_stability < NOW()) OR 
                    (next_due_date_attribute < NOW()) 
                    THEN 1 END) as Overdue,
                COUNT(CASE WHEN 
                    (next_due_date_grr BETWEEN NOW() AND NOW() + INTERVAL '30 days') OR 
                    (next_due_date_linearity BETWEEN NOW() AND NOW() + INTERVAL '30 days') OR 
                    (next_due_date_stability BETWEEN NOW() AND NOW() + INTERVAL '30 days') OR 
                    (next_due_date_attribute BETWEEN NOW() AND NOW() + INTERVAL '30 days') 
                    THEN 1 END) as DueSoon,
                COUNT(CASE WHEN next_due_date_attribute IS NOT NULL OR perform_date_attribute IS NOT NULL THEN NULL ELSE 1 END) as VariableCount,
                COUNT(CASE WHEN next_due_date_attribute IS NOT NULL OR perform_date_attribute IS NOT NULL THEN 1 END) as AttributeCount
            FROM msa.control_process_parameters
            WHERE is_active = true";

        return await conn.QuerySingleOrDefaultAsync<ControlMappingKpis>(sql) ?? new ControlMappingKpis();
    }

    public async Task<List<dynamic>> GetStudyHistoryForMappingAsync(Guid controlId, Guid processId, Guid parameterId)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        var sql = @"
            SELECT 
                s.study_id as StudyId,
                s.study_type as StudyType,
                s.status as Status,
                s.created_by as CreatedBy,
                s.created_date as CreatedDate,
                s.next_due_date as NextDueDate,
                s.result_summary::text as ResultSummary,
                s.comments as Comments
            FROM msa.studies s
            JOIN msa.control_numbers cn ON cn.machine_id = s.machine_id
            WHERE cn.control_id = @controlId
              AND s.process_id = @processId
              AND s.parameter_id = @parameterId
            ORDER BY s.created_date DESC";

        var data = await conn.QueryAsync<dynamic>(sql, new { controlId, processId, parameterId });
        return data.ToList();
    }

    public async Task<List<ControlMappingAudit>> GetControlMappingAuditLogsAsync(Guid controlId, Guid processId, Guid parameterId)
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        var sql = @"
            SELECT 
                audit_id as AuditId,
                action as Action,
                control_id as ControlId,
                process_id as ProcessId,
                parameter_id as ParameterId,
                user_id as UserId,
                username as Username,
                action_at as ActionAt
            FROM msa.control_mapping_audit
            WHERE control_id = @controlId
              AND process_id = @processId
              AND parameter_id = @parameterId
            ORDER BY action_at DESC";

        var data = await conn.QueryAsync<ControlMappingAudit>(sql, new { controlId, processId, parameterId });
        return data.ToList();
    }

    public async Task<List<ControlProcessParameter>> GetAllMappingsWithNamesAsync()
    {
        await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
        var sql = @"
            SELECT 
                cpp.cpp_id as CppId,
                cpp.control_id as ControlId,
                cpp.process_id as ProcessId,
                cpp.parameter_id as ParameterId,
                cpp.perform_date as PerformDate,
                cpp.next_due_date as NextDueDate,
                cpp.next_due_date_grr as NextDueDateGrr,
                cpp.next_due_date_linearity as NextDueDateLinearity,
                cpp.next_due_date_stability as NextDueDateStability,
                cpp.next_due_date_attribute as NextDueDateAttribute,
                cpp.perform_date_grr as PerformDateGrr,
                cpp.perform_date_linearity as PerformDateLinearity,
                cpp.perform_date_stability as PerformDateStability,
                cpp.perform_date_attribute as PerformDateAttribute,
                cn.is_variable as IsVariable,
                cpp.is_active as IsActive,
                cn.control_no as ControlNo,
                p.process_code as ProcessCode,
                p.process_name as ProcessName,
                param.parameter_code as ParameterCode,
                param.parameter_name as ParameterName
            FROM msa.control_process_parameters cpp
            JOIN msa.control_numbers cn ON cn.control_id = cpp.control_id
            JOIN msa.processes p ON p.process_id = cpp.process_id
            JOIN msa.parameters param ON param.parameter_id = cpp.parameter_id
            ORDER BY cn.control_no, p.process_code, param.parameter_code";

        var data = await conn.QueryAsync<ControlProcessParameter>(sql);
        return data.ToList();
    }
}

