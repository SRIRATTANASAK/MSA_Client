# Code Review Summary: MSA_Client

**วันที่ตรวจสอบ:** 2026-12-01  
**โปรเจกต์:** `C:\Project\MSA_Client\MSA_Client`  
**Target Framework:** `.NET 8.0` (`net8.0-windows`, WPF)  
**สถานะ Build (`dotnet build --no-restore`):** ✅ **Build succeeded** (`0 Warning(s)`, `0 Error(s)`)

---

## 1. ภาพรวมสถาปัตยกรรม (Architecture Overview)

โปรเจกต์เป็นแอปพลิเคชันเดสก์ท็อป WPF เชื่อมต่อฐานข้อมูล PostgreSQL (schema `msa`) โดยแบ่งโครงสร้างโฟลเดอร์ออกเป็นสัดส่วนชัดเจน:
- **`Config/`**: การตั้งค่าการเชื่อมต่อฐานข้อมูล (`AppConfig.cs`) และ SMTP (`EmailSettings.cs`)
- **`Models/`**: คลาสโมเดลข้อมูล (`User`, `Machine`, `Process`, `Parameter`, `ControlNumber`, ฯลฯ)
- **`Services/`**: Business Logic, การคำนวณทางสถิติ (`MsaCalculator.cs`), การเชื่อมต่อฐานข้อมูล (`MsaDbService.cs`, `AuthService.cs`), การส่งออก Excel (`MsaExcelService.cs`), และการส่งอีเมล (`EmailService.cs`)
- **`Views/`**: หน้าจอ XAML และ Code-behind (`*.xaml.cs`) สำหรับการจัดการข้อมูล การทำ MSA การอนุมัติ และการออกรายงาน
- **`Themes/`**: ไฟล์กำหนดสไตล์และธีมกลาง (`Theme.xaml`)

---

## 2. จุดแข็งที่พบ (Strengths)

1. **Build สะอาด ไม่มี Warning/Error:** โปรเจกต์คอมไพล์ผ่านสมบูรณ์ (`0 Warning(s)`, `0 Error(s)`).
2. **การป้องกัน SQL Injection:** ใช้ `Dapper` ร่วมกับ Parameterized Queries (`@username`, `@studyId` ฯลฯ) และจัดการ Connection ด้วย `await using var conn = new NpgsqlConnection(...)`.
3. **ความปลอดภัยของรหัสผ่าน:** ใช้ `BCrypt.Net-Next` (`BCrypt.Net.BCrypt.Verify`) ใน `AuthService.cs` สำหรับตรวจสอบรหัสผ่าน ไม่ได้เก็บเป็น Plaintext.
4. **ความถูกต้องของข้อมูล (Data Integrity):** ใน `MsaDbService.SaveStudyAsync` มีการใช้ Database Transaction (`BeginTransactionAsync`) ครอบการบันทึกข้อมูล Study และ Measurements.
5. **การจัดการสิทธิ์ (Role-Based Access):** `MainWindow.xaml.cs` มีการแยกการแสดงผลเมนูตาม Role (`ADMIN`, `USER` / `PROCESS`).

---

## 3. จุดที่ควรปรับปรุงและความเสี่ยง (Issues & Recommendations)

### 🔴 Critical: ข้อมูลสำคัญ (Credentials) ถูก Hardcode ในซอร์สโค้ด
- **ตำแหน่ง:** `Config/AppConfig.cs`
- **รายละเอียด:** มีการใส่รหัสผ่านฐานข้อมูล PostgreSQL (`Password = "..."`) ไว้ในโค้ดโดยตรง และไฟล์นี้ถูก track อยู่ใน Git
- **คำแนะนำ:** ย้ายค่า Connection String และรหัสผ่าน SMTP ไปเก็บใน Environment Variables หรือไฟล์ `appsettings.json` (ที่เพิ่มเข้า `.gitignore`) แทน

### 🟡 Medium: `AuthService.cs` มีขนาดใหญ่เกินไป (God Class)
- **ตำแหน่ง:** `Services/AuthService.cs` (1,452 บรรทัด)
- **รายละเอียด:** นอกจากงาน Authentication (Login, Reset Token) แล้ว ยังรวม CRUD ของ Master Data อื่นๆ ไว้ในคลาสเดียวกันทั้งหมด
- **คำแนะนำ:** แยกความรับผิดชอบออกเป็น Service ย่อย เช่น `UserService`, `MasterDataService` หรือ `PermissionService` เพื่อให้ง่ายต่อการอ่านและดูแลรักษา

### 🟡 Medium: ไม่มีชุดทดสอบอัตโนมัติ (Automated Tests)
- **รายละเอียด:** ยังไม่พบโปรเจกต์ Unit Test (เช่น `MSA_Client.Tests`) โดยเฉพาะสำหรับ `MsaCalculator.cs` ที่รับผิดชอบการคำนวณค่าทางสถิติ (Gage R&R, Linearity & Bias, Stability)
- **คำแนะนำ:** เพิ่ม Unit Test (xUnit หรือ NUnit) สำหรับ `MsaCalculator` เพื่อยืนยันความถูกต้องของสูตรคำนวณเมื่อมีการแก้ไขโค้ดในอนาคต

### 🟢 Low: รูปแบบการพัฒนา UI (Code-behind vs MVVM)
- **ตำแหน่ง:** `Views/*.xaml.cs`, `MainWindow.xaml.cs`
- **รายละเอียด:** ปัจจุบันเรียกใช้ Service และจัดการ State ใน Code-behind โดยตรง
- **คำแนะนำ:** สำหรับหน้าจอใหม่ๆ หรือการ Refactor ในอนาคต อาจพิจารณาใช้รูปแบบ MVVM เพื่อแยก UI ออกจาก Logic และช่วยให้ทดสอบได้ง่ายขึ้น

---

## 4. สถานะ Git ปัจจุบัน

- ยังมีไฟล์ที่แก้ไข (`modified`) และไฟล์ที่สร้างใหม่ (`untracked`) ค้างอยู่ใน Working Directory หลายไฟล์ (เช่น `Views/CriteriaWindow.xaml`, `Views/DataManagementView.xaml`, `Services/MsaCalculator.cs`, `Services/MsaDbService.cs`) ที่ยังไม่ได้ Commit ขึ้น GitHub
