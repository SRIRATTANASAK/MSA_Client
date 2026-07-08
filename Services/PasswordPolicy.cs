using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

namespace MSA_Client.Services;

public static class PasswordPolicy
{
    public static bool Validate(string password, out string error)
    {
        error = "";

        if (string.IsNullOrWhiteSpace(password))
        {
            error = "รหัสผ่านห้ามว่าง";
            return false;
        }

        if (password.Length < 8)
        {
            error = "รหัสผ่านต้องยาวอย่างน้อย 8 ตัวอักษร";
            return false;
        }

        if (!Regex.IsMatch(password, "[A-Za-z]"))
        {
            error = "รหัสผ่านต้องมีตัวอักษรภาษาอังกฤษอย่างน้อย 1 ตัว";
            return false;
        }

        if (!Regex.IsMatch(password, "[0-9]"))
        {
            error = "รหัสผ่านต้องมีตัวเลขอย่างน้อย 1 ตัว";
            return false;
        }

        // ✅ ถ้าพี่อยากบังคับ special character ให้เปิดบรรทัดนี้
        // if (!Regex.IsMatch(password, @"[\W_]"))
        // {
        //     error = "รหัสผ่านต้องมีอักขระพิเศษอย่างน้อย 1 ตัว";
        //     return false;
        // }

        return true;
    }
}
