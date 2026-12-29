# RightLangPlus

โปรแกรมช่วยแก้ภาษาไทย–อังกฤษ (Kedmanee) อัตโนมัติสำหรับ **Windows** เมื่อลืมสลับภาษาขณะพิมพ์ พร้อมสลับภาษาคีย์บอร์ดให้ตรงกับคำที่แก้ทันที

---

## ฟีเจอร์หลัก

- **แปลงภาษาอัตโนมัติ (Real-time & On Space/Enter):** พิมพ์ผิดภาษาแล้วโปรแกรมจะแปลงคำและสลับภาษาคีย์บอร์ดให้อัตโนมัติ
- **รองรับประโยคไทยพิมพ์ติดกันยาว ๆ:** ใช้ระบบตัดคำ (`CanSegmentThai`) เทียบกับดิกชันนารี ครอบคลุมสูงสุด 80 ตัวอักษร
- **Context Rule (`ร` → `I`):** เมื่อพิมพ์ `ร` ตามด้วยคำภาษาอังกฤษที่พบบ่อย (เช่น `am`, `will`, `want`, `have`, `know` ฯลฯ) จะแก้เป็น `I` ให้อัตโนมัติ
- **เรียนรู้พฤติกรรมการพิมพ์:**
  - กด **`Shift + Backspace`** เพื่อย้อนกลับคำที่แก้ผิด และบันทึกลง `dict/learned_ignore.txt` เพื่อไม่ให้แก้ซ้ำ
  - บันทึกคำที่พิมพ์ผิดบ่อยใน `dict/learned_habits.txt` เพื่อช่วยเพิ่มความแม่นยำในการแก้คำ
- **ป้องกันช่องกรอกข้อมูลสำคัญ:** พักการแปลงอัตโนมัติเมื่อเคอร์เซอร์อยู่ในช่อง **Password / Username / Email** (ผ่าน Windows UI Automation) และเว้นโปรแกรม Terminal (`cmd`, `powershell`, `wt`)
- **Start with Windows:** เปิด–ปิดการทำงานอัตโนมัติตอนเปิดเครื่องได้จากเมนู System Tray
- **Auto-Update:** ตรวจเช็กและอัปเดตเวอร์ชันใหม่จาก **GitHub Releases** ได้ในคลิกเดียว โดยไม่ลบคำศัพท์หรือพฤติกรรมส่วนตัวที่เรียนรู้ไว้

---

## วิธีติดตั้งและใช้งาน

1. ดาวน์โหลด `RightLangPlus.zip` จากหน้า [Releases](https://github.com/pasakornboo-bot/Right_lang_Plus/releases)
2. แตกไฟล์ไว้ในโฟลเดอร์ที่ต้องการ (ต้องมี `RightLangPlus.exe` และโฟลเดอร์ `dict/` อยู่ในโฟลเดอร์เดียวกัน)
3. ดับเบิลคลิกเปิด **`RightLangPlus.exe`** (จะแสดงไอคอน **`RL`** ที่ System Tray มุมขวาล่าง)

> **ความต้องการของระบบ:** Windows 10 / 11 (มี .NET Framework 4.x มาในระบบอยู่แล้ว)

---

## คีย์ลัดและเมนู System Tray

| คำสั่ง / คีย์ลัด | การทำงาน |
|---|---|
| **`Shift + CapsLock`** | แปลงข้อความที่ลากคลุมเลือกไว้ |
| **`Shift + Backspace`** | ย้อนกลับคำล่าสุดที่โปรแกรมแก้ผิด และจำไว้ไม่ให้แก้อีก |
| **Auto-Convert: ON / OFF** | เปิด–ปิดการแปลงภาษาอัตโนมัติชั่วคราว |
| **Start with Windows** | เปิด–ปิดการทำงานอัตโนมัติตอนเปิดเครื่อง |
| **Open dict folder** | เปิดโฟลเดอร์ `dict/` เพื่อเพิ่มคำศัพท์เอง (`user.th.txt` / `user.en.txt`) |
| **Reload dictionaries** | โหลดดิกชันนารีใหม่โดยไม่ต้องปิดโปรแกรม |
| **Check for Updates...** | ตรวจสอบและอัปเดตเป็นเวอร์ชันล่าสุดจาก GitHub Releases |

---

## การ Build จาก Source Code

```powershell
.\build.ps1
```

ไฟล์ที่ได้จะอยู่ที่ `RightLangPlus.exe`

---

## การปล่อยเวอร์ชันใหม่ (Release)

1. อัปเดต `CurrentVersion` ใน `AutoUpdater.cs` (เช่น `"1.1.0"` → `"1.2.0"`)
2. รัน `.\build.ps1` เพื่อทดสอบ
3. Commit และ push tag เวอร์ชันใหม่:
   ```powershell
   git add .
   git commit -m "Release v1.2.0"
   git tag v1.2.0
   git push origin main --tags
   ```
4. GitHub Actions (`.github/workflows/release.yml`) จะ build, ซิป `RightLangPlus.zip` และสร้าง Release ให้อัตโนมัติ
