# MSA_Client (Measurement System Analysis Client)

แอปพลิเคชันเดสก์ท็อปสำหรับระบบวิเคราะห์ระบบการวัด (**Measurement System Analysis - MSA**) พัฒนาด้วย **C# / WPF (.NET 8.0)** เชื่อมต่อฐานข้อมูล **PostgreSQL** เพื่อรองรับการจัดการข้อมูลพื้นฐาน การวางแผนและดำเนินการทดสอบ MSA การคำนวณผลทางสถิติ การอนุมัติผล และการออกรายงาน Excel

---

## ฟีเจอร์หลัก (Key Features)

- **ระบบยืนยันตัวตนและสิทธิ์การใช้งาน (Authentication & Permissions)**
  - เข้าสู่ระบบด้วยรหัสผ่านที่เข้ารหัสด้วย `BCrypt`
  - รองรับการเปลี่ยนรหัสผ่าน, ลืมรหัสผ่าน และรีเซ็ตรหัสผ่านผ่านอีเมล (`MailKit`)
  - กำหนดสิทธิ์การเข้าถึงระดับ Process สำหรับผู้ใช้งานแต่ละคน
- **การจัดการข้อมูลหลัก (Master Data Management)**
  - จัดการข้อมูลผู้ใช้งาน (`UserManagementView`), เครื่องจักร (`MachineManagementView`), กระบวนการผลิต (`ProcessManagementView`), และพารามิเตอร์ (`ParameterManagementView`)
  - จัดการการจับคู่ Control Number กับ Process และ Parameter (`ControlMappingView`, `ControlMappingSummaryView`)
- **การดำเนินการและประเมินผล MSA (MSA Execution & Evaluation)**
  - บันทึกผลการวัดและคำนวณค่าสถิติ MSA (`MSAExecutionView`, `MSAEvaluationWindow`, `MsaCalculator`)
  - ตรวจสอบเกณฑ์การยอมรับ (`CriteriaWindow`)
- **ระบบอนุมัติและรายงาน (Approval & Reporting)**
  - ตรวจสอบและอนุมัติ/ปฏิเสธผล MSA พร้อมบันทึกเหตุผล (`MSAApprovalView`, `RejectCommentWindow`)
  - สรุปรายงานและส่งออกไฟล์ Excel ด้วย `EPPlus` (`SummaryReportView`, `MSAReportWindow`, `MsaExcelService`)

---

## เทคโนโลยีที่ใช้ (Tech Stack)

- **Framework:** .NET 8.0 (`net8.0-windows`), WPF
- **Database:** PostgreSQL (`Npgsql` 10.0.2, `Dapper` 2.1.72)
- **Security:** `BCrypt.Net-Next` 4.1.0
- **Excel Export:** `EPPlus` 7.5.0
- **Email Service:** `MailKit` 4.16.0

---

## โครงสร้างโปรเจกต์ (Project Structure)

```text
MSA_Client/
├── Config/                 # การตั้งค่าฐานข้อมูลและ SMTP (AppConfig.cs, EmailSettings.cs)
├── Images/                 # ไฟล์รูปภาพประกอบ UI
├── Models/                 # Data Models (User, Process, Machine, Parameter, ControlNumber ฯลฯ)
├── Properties/             # Publish profiles และการตั้งค่าโปรเจกต์
├── Services/               # Business Logic, DB Service, Calculator, Excel & Email Services
├── Themes/                 # ไฟล์ธีมและสไตล์ของ WPF (Theme.xaml)
├── Views/                  # หน้าต่าง (Windows) และ UserControls ทั้งหมดของระบบ
├── App.xaml(.cs)           # จุดเริ่มต้นของแอปพลิเคชัน
├── MainWindow.xaml(.cs)    # หน้าต่างหลักของโปรแกรม
├── LoginWindow.xaml(.cs)   # หน้าต่างเข้าสู่ระบบ
├── MSA_Client.csproj       # ไฟล์กำหนดค่าโปรเจกต์ .NET
└── msa_db_backup.sql       # ไฟล์สำรองโครงสร้าง/ข้อมูลฐานข้อมูล PostgreSQL
```

---

## การติดตั้งและเริ่มต้นใช้งาน (Getting Started)

### 1. ข้อกำหนดเบื้องต้น (Prerequisites)
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (Windows)
- [PostgreSQL](https://www.postgresql.org/download/) (แนะนำเวอร์ชัน 15 ขึ้นไป)
- Visual Studio 2022 หรือ IDE ที่รองรับ .NET 8 WPF

### 2. การตั้งค่าฐานข้อมูล (Database Setup)
1. สร้างฐานข้อมูลชื่อ `msa_db` และ schema ชื่อ `msa` ใน PostgreSQL
2. Restore โครงสร้างฐานข้อมูลจากไฟล์ `msa_db_backup.sql`:
   ```bash
   psql -U postgres -d msa_db -f msa_db_backup.sql
   ```
3. ตรวจสอบและอัปเดตค่าการเชื่อมต่อใน `Config/AppConfig.cs`:
   ```csharp
   Host = "localhost",
   Port = 5432,
   Database = "msa_db",
   Username = "YOUR_DB_USERNAME",
   Password = "YOUR_DB_PASSWORD",
   SearchPath = "msa"
   ```

### 3. การตั้งค่าอีเมล (SMTP Configuration)
แก้ไขข้อมูล SMTP ใน `Config/AppConfig.cs` สำหรับฟีเจอร์รีเซ็ตรหัสผ่าน:
```csharp
public static EmailSettings Email = new EmailSettings
{
    Host = "YOUR_SMTP_HOST",
    Port = 587,
    UseStartTls = true,
    Username = "YOUR_SMTP_USERNAME",
    Password = "YOUR_SMTP_PASSWORD",
    FromEmail = "msa-system@company.com",
    FromName = "MSA System"
};
```

### 4. การ Build และรันโปรเจกต์
```bash
dotnet restore
dotnet build
dotnet run
```
หรือเปิดไฟล์ `MSA_Client.slnx` ด้วย Visual Studio แล้วกด **Start (F5)**
