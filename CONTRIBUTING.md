# แนวทางการมีส่วนร่วมพัฒนา (Contributing Guidelines)

ขอบคุณที่สนใจร่วมพัฒนาโปรเจกต์ **MSA_Client**! เอกสารนี้สรุปแนวทางปฏิบัติสำหรับการแก้ไขโค้ดและการส่งการเปลี่ยนแปลงเข้าสู่ Repository

---

## การตั้งค่าสภาพแวดล้อม (Development Setup)

1. Clone repository:
   ```bash
   git clone https://github.com/SRIRATTANASAK/MSA_Database.git
   cd MSA_Client
   ```
2. ตรวจสอบว่าติดตั้ง **.NET 8.0 SDK** และ **PostgreSQL** เรียบร้อยแล้ว
3. ตั้งค่าฐานข้อมูลและ Connection String ใน `Config/AppConfig.cs` (ระวังไม่ให้ commit รหัสผ่านจริงขึ้น GitHub)

---

## แนวทางการเขียนโค้ด (Code Conventions)

- **โครงสร้างไฟล์:**
  - `Models/`: ใช้สำหรับเก็บคลาสข้อมูล (POCO / Entities)
  - `Services/`: ใช้สำหรับ Business Logic, การคำนวณ (`MsaCalculator`), และการเชื่อมต่อฐานข้อมูล (`MsaDbService`)
  - `Views/`: ใช้สำหรับไฟล์ `.xaml` และ `.xaml.cs` ของหน้าจอต่างๆ
- **Naming:** ใช้ PascalCase สำหรับชื่อคลาส, เมธอด, Property และใช้ camelCase สำหรับตัวแปรภายในเมธอด
- **ความปลอดภัย:** ห้าม commit ข้อมูล sensitive เช่น รหัสผ่านฐานข้อมูลจริง หรือรหัสผ่าน SMTP ลงในโค้ด

---

## ขั้นตอนการส่ง Pull Request / Commit

1. สร้าง Branch ใหม่จาก `master` สำหรับฟีเจอร์หรือการแก้ไขบั๊ก:
   ```bash
   git checkout -b feature/your-feature-name
   ```
2. ตรวจสอบว่าโปรเจกต์สามารถ Build ผ่านโดยไม่มี Error:
   ```bash
   dotnet build
   ```
3. Commit การเปลี่ยนแปลงด้วยข้อความที่สื่อความหมายชัดเจน:
   ```bash
   git commit -m "feat: add new MSA evaluation criteria"
   ```
4. Push ขึ้น GitHub และสร้าง Pull Request พร้อมอธิบายรายละเอียดการเปลี่ยนแปลง
