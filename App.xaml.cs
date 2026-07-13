using System.Windows;
using OfficeOpenXml;
using Npgsql;
using Dapper;
using System;
using System.Threading.Tasks;
using MSA_Client.Config;

namespace MSA_Client
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
#pragma warning disable CS0618
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
#pragma warning restore CS0618

            // Run database migration asynchronously in background
            // Task.Run(async () =>
            // {
            //     try
            //     {
            //         await RunDbMigrationAsync();
            //     }
            //     catch (Exception ex)
            //     {
            //         System.Diagnostics.Debug.WriteLine($"Migration Error: {ex.Message}");
            //     }
            // });

            base.OnStartup(e);
        }

        private static bool IsParameterVariable(string paramName)
        {
            string lower = paramName.ToLower();
            if (lower.Contains("visual") || 
                lower.Contains("solderability") || 
                lower.Contains("void") || 
                lower.Contains("scratch") || 
                lower.Contains("incomplete") || 
                lower.Contains("missing") || 
                lower.Contains("exposed copper") || 
                lower.Contains("baking test"))
            {
                return false; // Attribute
            }
            return true; // Variable
        }

        private static async Task RunDbMigrationAsync()
        {
            // Compact mapping data string from PDF
            string mappingData = @"01-1042|IQC|Bulb diameter|2025-08-03
01-1060|Die Attach|Die shear|2025-08-07
01-1068|IQC|Thickness|2025-08-14
01-1137|IQC|Tensile strength|2025-09-02
01-2435|Backgrinding|Roughness|2026-07-08
01-2438|IQC|D/A pad width|2025-08-29
01-2457|Wire Bond|Heater Block Temp.CH1|2026-08-22
01-2457|Wire Bond|Heater Block Temp.CH2|2026-08-22
01-2561|Backgrinding|Roughness|2025-09-05
01-2615|IQC|Core reel diameter|2025-08-13
01-2678|TF (DTFS)|Coplanarity|2025-08-07
01-2678|TF (DTFS)|Stand-off|2025-08-07
01-2678-A|Saw Singulation|Coplanarity|2025-07-11
01-2678-B|Saw Singulation|Ball array offset (GX)|2025-07-24
01-2678-B|Saw Singulation|Ball array offset (GY)|2025-07-24
01-2678-B|Saw Singulation|Ball Diameter/Width|2025-07-24
01-2678-B|Saw Singulation|Coplanarity|2025-07-24
01-2678-B|Saw Singulation|Package Dimension|2025-07-24
01-2830|Wire Bond|Ball Shear|2025-08-21
01-2830|Wire Bond|Wire Pull|2025-08-21
01-2861|Ball Attach|Solder Ball Height|2025-09-11
01-2871|IQC|Thickness|2025-08-15
01-2872|IQC|Width|2025-09-05
01-2875|Die Attach|Die shear|2025-08-07
01-2875|Wire Bond|Ball Shear|2025-08-07
01-2875|Wire Bond|Wire Pull|2025-08-07
01-2899|Ball Attach|Solder Ball Shear|2025-11-21
01-3118|Wire Bond|Contact Angle|2025-10-09
01-3440|IQC|Dam bar length|2025-08-14
01-3441|IQC|Spiral flow|2025-08-13
01-3516|IQC|Tablet weight|2025-08-14
01-3528|Plating|Solder Thickness Pure Tin|2026-07-03
01-3547|Saw Singulation|1st Land Position|2026-03-24
01-3547|Saw Singulation|Coplanarity|2026-03-24
01-3547|Saw Singulation|D-Package Dimension|2026-03-24
01-3547-A|Molding|Mold offset (Axis-X)|2026-03-20
01-3547-A|Molding|Mold offset (Axis-Y)|2026-03-20
01-3547-B|Saw Singulation|Coplanarity|2026-05-19
01-3569|Backgrinding|Postgrind Wafer Thickness|2025-10-11
01-3571|FA Lab|Ball Shear|2025-01-19
01-3571|FA Lab|Wire Pull|2025-01-19
01-3620-A|FA Lab|Wire Loop Height|2025-01-21
01-3729|Wire Bond|Ball Shear|2025-12-12
01-3729|Wire Bond|Wire Pull|2025-12-12
01-3771|Saw Singulation|Ball array offset (GX)|2026-03-03
01-3771|Saw Singulation|Ball array offset (GY)|2026-03-03
01-3771|Saw Singulation|Ball Diameter/Width|2026-03-03
01-3771|Saw Singulation|Coplanarity|2026-03-03
01-3771|Saw Singulation|Package Dimension|2026-03-03
01-3771-A|Saw Singulation|Ball array offset (GX)|2026-03-06
01-3771-A|Saw Singulation|Ball array offset (GY)|2026-03-06
01-3771-A|Saw Singulation|Ball Diameter/Width|2026-03-06
01-3771-A|Saw Singulation|Coplanarity|2026-03-06
01-3771-A|Saw Singulation|Package Dimension|2026-03-06
01-3833|FA Lab|Package Dimension|2026-01-23
01-3897|IQC|D/A pad width|2026-05-17
01-3961|IQC|Wire Weight|2025-11-18
01-4192|Pkg Inspection|Lead Coplanarity|2025-12-25
01-4192|Pkg Inspection|Stand-off|2025-12-25
01-4193|Pkg Inspection|Lead Coplanarity|2025-02-07
01-4193|Pkg Inspection|Stand-off|2025-02-07
01-4210|IQC|Shipping box width|2025-08-18
01-4226|Ball Attach|Ionic Content|2025-08-29
01-4327|Die Attach|Die Tilt|2026-01-17
01-4327|Die Attach|Epoxy thickness/stand-off|2026-01-17
01-4327|Wire Bond|Ball Size (X-Axis)|2026-01-17
01-4327|Wire Bond|Ball Size (Y-Axis)|2026-01-17
01-4327|Wire Bond|Wire Loop Height|2026-01-17
01-4328|Die Attach|Die Tilt|2026-05-12
01-4328|Die Attach|Epoxy thickness/stand-off|2026-05-12
01-4329|Die Attach|Die Tilt|2026-03-15
01-4329|Die Attach|Epoxy thickness/stand-off|2026-03-15
01-4329|Wire Bond|Ball Size (X-Axis)|2026-03-15
01-4329|Wire Bond|Ball Size (Y-Axis)|2026-03-15
01-4329|Wire Bond|Wire Loop Height|2026-03-15
01-4329-A|Laser Mark|Mark Depth|2025-10-22
01-4330|Die Attach|Die Tilt|2025-10-22
01-4330|Die Attach|Epoxy thickness/stand-off|2025-10-22
01-4330|Wire Bond|Ball Size (X-Axis)|2025-10-22
01-4330|Wire Bond|Ball Size (Y-Axis)|2025-10-22
01-4330|Wire Bond|Wire Pull|2025-10-22
01-4331|Wafer Saw|Laser groove (Axis-X)|2026-06-19
01-4331|Wafer Saw|Laser groove (Axis-Z)|2026-06-19
01-4419|Solder Plate|Carbon Content|2026-04-10
01-4448|Plating|Solder Thickness Pure Tin|2025-12-27
01-4455|IQC|Depressed pad depth|2025-08-30
01-4469|Wire Bond|Ball Shear|2025-08-23
01-4474|FA Lab|Ball Shear|2024-09-24
01-4474|FA Lab|Wire Pull|2024-09-24
A002|TF (DTFS)|Visual criteria|2025-07-10
A004|Plating|Solderability|2025-07-26
A005|Molding|Wire Sweep|2024-08-14
A006|FOI|Visual criteria|2025-10-09
A007|FOI|Visual criteria|2025-10-09
A026|Plating|Visual Inspection|2026-06-26
A028|Plating|%SN Pure Tin|2026-07-02
A029|Plating|Baking Test (Pure Tin)|2026-06-26
A030|Molding|Visual criteria|2025-11-29
A031|Molding|Visual criteria|2025-11-29
A032|Saw Singulation|Visual criteria|2026-05-24
A033|Molding|Visual criteria (Shifted Lead)|2024-08-14
A034|Molding|Visual Criteria (Void, Incomplete)|2025-10-04
A035|Saw Singulation|Package Dimension|2026-04-08
A036|Saw Singulation|Package Dimension|2026-04-08
A037|Saw Singulation|Package Dimension|2026-04-23
A038|Molding|Bas bar deformation|2026-05-26
A039|TF (DTFS)|Stand-off|2026-06-07
A040|Saw Singulation|Package Dimension|2025-08-06
A041|FOI Lead|Exposed Copper|2025-07-14
A041|FOI Lead|Mold Void|2025-07-14
A042|FOI Lead|Exposed Copper|2025-07-12
A042|FOI Lead|Mold Void|2025-07-12
A043|FOI Lead|Exposed Copper|2025-07-12
A043|FOI Lead|Mold Void|2025-07-12
A044|FOI Lead|Exposed Copper|2025-07-12
A044|FOI Lead|Mold Void|2025-07-12
A045|FOI Lead|Exposed Copper|2025-07-12
A045|FOI Lead|Mold Void|2025-07-12
A046|Molding|Void in mold under fill (MUF)|2026-06-26
A048|Marking|Incomplete/Missing/Scratch|2025-12-11
A049|Marking|Visual criteria|2025-12-11
A050|Marking|Incomplete/Missing/Scratch|2026-02-13
A051|Molding|Visual criteria|2026-02-13
A061|Wire Bond|Visual (sagging wire)|2026-07-02
A063|Wire Bond|Cratering|2025-10-11
A064|Wire Bond|Al Remain|2025-10-28
A065|Wire Bond|Free air Ball|2025-10-28
A066|Die Attach|Visual Criteria (Void, Incomplete)|2025-10-01
BKC_DPF-001|Packing|Peel Strength|2025-05-08
BKC_INY-001|Packing|Lead Coplanarity|2025-11-06
BKC_INY-001|Pkg Inspection|Bend Lead|2025-11-06
BKC_INY-001|Pkg Inspection|Pad Width|2025-11-06
BKC_J750-006|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-010|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-017|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-018|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-021|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-029|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-030|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-032|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-040|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-042|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-046|Test|SPEED/VOL/ICCSB|2024-08-07
BKC_J750-047|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-051|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-052|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-053|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-055|Test|SPEED/VOL/ICCSB|2024-08-16
BKC_J750-056|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-057|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-058|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-059|Test|SPEED/VOL/ICCSB|2024-08-07
BKC_J750-060|Test|SPEED/VOL/ICCSB|2024-08-14
BKC_J750-062|Test|SPEED/VOL/ICCSB|2024-08-08
BKC_J750-067|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-068|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-069|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-070|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-074|Test|SPEED/VOL/ICCSB|2024-09-01
BKC_J750-076|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-077|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-078|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-079|Test|SPEED/VOL/ICCSB|2024-07-15
BKC_J750-081|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-082|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-090|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_J750-094|Test|SPEED/VOL/ICCSB|2025-10-09
BKC_KLA-121|Pkg Inspection|Bend Lead|2025-05-08
BKC_KLA-121|Pkg Inspection|Lead Coplanarity|2025-05-08
BKC_KLA-121|Pkg Inspection|Pad Width|2025-05-08
BKC_KLA-122|Pkg Inspection|Bend Lead|2026-04-01
BKC_KLA-122|Pkg Inspection|Lead Coplanarity|2026-04-01
BKC_KLA-122|Pkg Inspection|Pad Width|2026-04-01
BKC_V93K-001|Test|SPEED/VOL/ICCSB|2026-04-01
BKC_V93K-002|Test|SPEED/VOL/ICCSB|2026-04-01
BKC_V93K-003|Test|SPEED/VOL/ICCSB|2026-04-01
BKC_V93K-004|Test|SPEED/VOL/ICCSB|2026-04-01
BKC_V93K-005|Test|SPEED/VOL/ICCSB|2026-04-01
BKC_V93K-006|Test|SPEED/VOL/ICCSB|2026-04-01
BKC_V93K-007|Test|SPEED/VOL/ICCSB|2026-04-01
BKC_V93K-008|Test|SPEED/VOL/ICCSB|2026-04-01
BKC_V93K-009|Test|SPEED/VOL/ICCSB|2026-04-01
BKC_V93K-010|Test|SPEED/VOL/ICCSB|2026-04-01
BKC_V93K-011|Test|SPEED/VOL/ICCSB|2026-04-01
BKC_V93K-012|Test|SPEED/VOL/ICCSB|2026-04-01
CYBTM1001|Test|SPEED/VOL/ICCSB|2026-07-03
CYBTM1002|Test|SPEED/VOL/ICCSB|2024-11-29
ICOS001|Pkg Inspection|Ball Coplanarity|2026-04-09
ICOS001|Pkg Inspection|Bend Lead|2026-04-09
ICOS001|Pkg Inspection|Lead Coplanarity|2026-04-09
ICOS001-A|Pkg Inspection|Ball array offset|2026-04-09
ICOS001-TPA|Pkg Inspection|Terminal Pitch|2026-04-09
ICOS002|Pkg Inspection|Ball Coplanarity|2026-05-07
ICOS002|Pkg Inspection|Bend Lead|2026-05-07
ICOS002|Pkg Inspection|Lead Coplanarity|2026-05-07
ICOS002-A|Pkg Inspection|Ball array offset|2026-05-07
ICOS004|Pkg Inspection|Ball Coplanarity|2025-08-16
ICOS004|Pkg Inspection|Bend Lead|2025-08-16
ICOS004|Pkg Inspection|Lead Coplanarity|2025-08-16
ICOS004-A|Packing|Ball array offset|2024-08-16
ICOS005|Pkg Inspection|Ball Coplanarity|2025-09-13
ICOS005|Pkg Inspection|Bend Lead|2025-09-13
ICOS005|Pkg Inspection|Lead Coplanarity|2025-09-13
ICOS005-A|Pkg Inspection|Ball array offset|2024-09-13
ICOS006|Pkg Inspection|Ball Coplanarity|2025-09-04
ICOS006|Pkg Inspection|Bend Lead|2025-09-04
ICOS006|Pkg Inspection|Lead Coplanarity|2025-09-04
ICOS006-A|Pkg Inspection|Ball array offset|2024-09-04
IFXT01|Test|SPEED/VOL/ICCSB|2026-03-25
IFXT02|Test|SPEED/VOL/ICCSB|2026-03-25
IFXT03|Test|SPEED/VOL/ICCSB|2026-03-25
IFXT04|Test|SPEED/VOL/ICCSB|2026-03-25
IFXT05|Test|SPEED/VOL/ICCSB|2026-03-25
IFXT06|Test|SPEED/VOL/ICCSB|2026-03-25
IFXT07|Test|SPEED/VOL/ICCSB|2026-03-25
IFXT08|Test|SPEED/VOL/ICCSB|2026-03-25
IFXT09|Test|SPEED/VOL/ICCSB|2026-03-25
IFXT10|Test|SPEED/VOL/ICCSB|2024-03-26
IFXT11|Test|SPEED/VOL/ICCSB|2026-03-25
IFXT12|Test|SPEED/VOL/ICCSB|2026-03-25
IQC001|IQC|Visual Inspection|2024-03-18
IQC002|IQC|Visual Inspection|2024-03-18
IQC003|IQC|Visual Inspection|2024-03-18
IQC004|IQC|Visual Inspection|2025-01-16
IQC005|IQC|Visual Inspection|2024-03-18
IQC006|IQC|Visual Inspection|2024-03-18
IQC007|IQC|Visual Inspection|2025-01-16
IQC008|IQC|Visual Inspection|2025-01-16
IQC009|IQC|Visual Inspection|2025-01-16
KLA7-001|Pkg Inspection|Ball Coplanarity|2025-06-19
KLA7-002|Pkg Inspection|Ball Coplanarity|2026-04-01
KLA7-003|Pkg Inspection|Bend Lead|2025-05-29
KLA7-003|Pkg Inspection|Lead Coplanarity|2025-05-29
KLA7-003|Pkg Inspection|Pad Width|2025-05-29
MEOT013|Marking|Mark Defect TS048|2026-01-20
MEOT013|Marking|Mark Defect VBK048|2026-01-20
MEOT017|Marking|Mark Defect TS048|2026-03-05
MEOT017|Marking|Mark Defect VBK048|2026-03-05
MEOT018|Marking|Mark Defect TS048|2026-05-13
MEOT018|Marking|Mark Defect VBK048|2026-05-13
P268TR25|Pkg Inspection|Bend Lead|2026-04-01
P268TR25|Pkg Inspection|Lead Coplanarity|2026-04-01
P268TR25-ATP|Pkg Inspection|Terminal Pitch|2026-01-23
P268TR27|Pkg Inspection|Bend Lead|2024-04-26
P268TR27|Pkg Inspection|Lead Coplanarity|2024-04-26
P268TR27-ATP|Pkg Inspection|Terminal Pitch|2025-01-23
P98TR23|Packing|Visual Inspection|2025-02-27
P98TR24|Packing|Visual Inspection|2025-02-27
P98TR29|Packing|Visual Inspection|2025-02-27
P98TR30|Packing|Visual Inspection|2025-02-27
PBGPD-001|Packing|Peel Strength|2025-12-16
PBGPD-002|Packing|Peel Strength|2025-12-17
SPT07|Test|SPEED/VOL/ICCSB|2025-11-03
SPT08|Test|SPEED/VOL/ICCSB|2025-11-03
SPT09|Test|SPEED/VOL/ICCSB|2025-11-03
SPT10|Test|SPEED/VOL/ICCSB|2025-11-03
SPT12|Test|SPEED/VOL/ICCSB|2025-11-03
SPT13|Test|SPEED/VOL/ICCSB|2025-11-03
SPT14|Test|SPEED/VOL/ICCSB|2025-11-03
SPT16|Test|SPEED/VOL/ICCSB|2025-11-03
SPT17|Test|SPEED/VOL/ICCSB|2025-11-03
SPT18|Test|SPEED/VOL/ICCSB|2025-11-03
SPT19|Test|SPEED/VOL/ICCSB|2025-11-03
SPT20|Test|SPEED/VOL/ICCSB|2025-11-03
SPT21|Test|SPEED/VOL/ICCSB|2025-11-03
SPT22|Test|SPEED/VOL/ICCSB|2025-11-03
SPT23|Test|SPEED/VOL/ICCSB|2025-11-03
SPT24|Test|SPEED/VOL/ICCSB|2025-11-03
SPT25|Test|SPEED/VOL/ICCSB|2025-11-03
SPT26|Test|SPEED/VOL/ICCSB|2025-11-03
SPT27|Test|SPEED/VOL/ICCSB|2025-11-03
SPT28|Test|SPEED/VOL/ICCSB|2025-11-03
SPT29|Test|SPEED/VOL/ICCSB|2025-11-03
SPT30|Test|SPEED/VOL/ICCSB|2025-11-03
SPT31|Test|SPEED/VOL/ICCSB|2025-11-03
SPT32|Test|SPEED/VOL/ICCSB|2025-11-03
SPT34|Test|SPEED/VOL/ICCSB|2025-11-03
SPT35|Test|SPEED/VOL/ICCSB|2025-11-03
SPT36|Test|SPEED/VOL/ICCSB|2025-11-03
SPT38|Test|SPEED/VOL/ICCSB|2025-11-03
SPT39|Test|SPEED/VOL/ICCSB|2025-11-03
SPT40|Test|SPEED/VOL/ICCSB|2025-11-03
SPT41|Test|SPEED/VOL/ICCSB|2025-11-03
SPT43|Test|SPEED/VOL/ICCSB|2025-11-03
SPT44|Test|SPEED/VOL/ICCSB|2025-11-03
SPT45|Test|SPEED/VOL/ICCSB|2025-11-03
SPT46|Test|SPEED/VOL/ICCSB|2025-11-03
SPT47|Test|SPEED/VOL/ICCSB|2025-11-03
SPT48|Test|SPEED/VOL/ICCSB|2025-11-03
SPT49|Test|SPEED/VOL/ICCSB|2025-11-03
SPT50|Test|SPEED/VOL/ICCSB|2025-11-03
SPT51|Test|SPEED/VOL/ICCSB|2025-11-03
SPT52|Test|SPEED/VOL/ICCSB|2025-11-03
SPT53|Test|SPEED/VOL/ICCSB|2025-11-03
SPT54|Test|SPEED/VOL/ICCSB|2025-11-03
SPT55|Test|SPEED/VOL/ICCSB|2025-11-03
SPT56|Test|SPEED/VOL/ICCSB|2025-11-03
SPT57|Test|SPEED/VOL/ICCSB|2025-11-03
SPTX001|Test|SPEED/VOL/ICCSB|2025-10-02
SPTX002|Test|SPEED/VOL/ICCSB|2025-10-02
SPTX003|Test|SPEED/VOL/ICCSB|2024-10-02
SPTX004|Test|SPEED/VOL/ICCSB|2025-10-02
SPTX005|Test|SPEED/VOL/ICCSB|2025-10-02
TSADV064-083|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-088|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-089|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-090|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-093|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-094|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-095|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-097|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-100|Test|SPEED/VOL/ICCSB|2025-04-23
TSADV064-101|Test|SPEED/VOL/ICCSB|2025-04-23
TSADV064-102|Test|SPEED/VOL/ICCSB|2025-04-23
TSADV064-103|Test|SPEED/VOL/ICCSB|2025-04-23
TSADV064-104|Test|SPEED/VOL/ICCSB|2025-04-23
TSADV064-105|Test|SPEED/VOL/ICCSB|2025-04-23
TSADV064-112|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-113|Test|SPEED/VOL/ICCSB|2025-04-23
TSADV064-114|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-118|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-122|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-123|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-128|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-131|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-132|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-137|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-144|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-145|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-150|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-151|Test|SPEED/VOL/ICCSB|2024-12-20
TSADV064-155|Test|SPEED/VOL/ICCSB|2024-04-11
TSADV064-156|Test|SPEED/VOL/ICCSB|2024-08-25";

            try
            {
                await using var conn = new NpgsqlConnection(AppConfig.ConnectionString);
                await conn.OpenAsync();

                string[] lines = mappingData.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string line in lines)
                {
                    string[] parts = line.Split('|');
                    if (parts.Length < 4) continue;

                    string controlNo = parts[0].Trim();
                    string processName = parts[1].Trim();
                    string parameterName = parts[2].Trim();
                    if (!DateTime.TryParse(parts[3].Trim(), out DateTime dueDate)) continue;

                    bool isVariable = IsParameterVariable(parameterName);

                    // 1. Get or Create Machine
                    var machine = await conn.QueryFirstOrDefaultAsync<dynamic>(
                        "select machine_id from msa.machines where machine_code = @controlNo",
                        new { controlNo });

                    Guid machineId;
                    if (machine == null)
                    {
                        machineId = Guid.NewGuid();
                        await conn.ExecuteAsync(@"
                            insert into msa.machines (machine_id, machine_code, machine_name, is_active)
                            values (@machineId, @controlNo, @controlNo, true)",
                            new { machineId, controlNo });
                    }
                    else
                    {
                        machineId = machine.machine_id;
                    }

                    // 2. Get or Create Control Number
                    var control = await conn.QueryFirstOrDefaultAsync<dynamic>(
                        "select control_id from msa.control_numbers where control_no = @controlNo",
                        new { controlNo });

                    Guid controlId;
                    if (control == null)
                    {
                        controlId = Guid.NewGuid();
                        await conn.ExecuteAsync(@"
                            insert into msa.control_numbers (control_id, machine_id, control_no, description, is_active, is_variable)
                            values (@controlId, @machineId, @controlNo, @controlNo, true, @isVariable)",
                            new { controlId, machineId, controlNo, isVariable });
                    }
                    else
                    {
                        controlId = control.control_id;
                        // ✅ FORCE UPDATE is_variable for existing records to ensure correct UI visibility sync
                        await conn.ExecuteAsync(@"
                            update msa.control_numbers
                            set is_variable = @isVariable
                            where control_id = @controlId",
                            new { controlId, isVariable });
                    }

                    // 3. Get or Create Process
                    var process = await conn.QueryFirstOrDefaultAsync<dynamic>(
                        "select process_id from msa.processes where lower(process_name) = lower(@processName)",
                        new { processName });

                    Guid processId;
                    if (process == null)
                    {
                        processId = Guid.NewGuid();
                        string processCode = "PRO-" + Guid.NewGuid().ToString().Substring(0, 8).ToUpper();
                        await conn.ExecuteAsync(@"
                            insert into msa.processes (process_id, process_code, process_name, is_active)
                            values (@processId, @processCode, @processName, true)",
                            new { processId, processCode, processName });
                    }
                    else
                    {
                        processId = process.process_id;
                    }

                    // 4. Get or Create Parameter
                    var parameter = await conn.QueryFirstOrDefaultAsync<dynamic>(
                        "select parameter_id from msa.parameters where lower(parameter_name) = lower(@parameterName)",
                        new { parameterName });

                    Guid parameterId;
                    if (parameter == null)
                    {
                        parameterId = Guid.NewGuid();
                        string parameterCode = "PA-" + Guid.NewGuid().ToString().Substring(0, 8).ToUpper();
                        await conn.ExecuteAsync(@"
                            insert into msa.parameters (parameter_id, parameter_code, parameter_name, is_active)
                            values (@parameterId, @parameterCode, @parameterName, true)",
                            new { parameterId, parameterCode, parameterName });
                    }
                    else
                    {
                        parameterId = parameter.parameter_id;
                    }

                    // 5. Get or Create Control Process Parameter (mapping)
                    var cpp = await conn.QueryFirstOrDefaultAsync<dynamic>(@"
                        select cpp_id from msa.control_process_parameters
                        where control_id = @controlId and process_id = @processId and parameter_id = @parameterId",
                        new { controlId, processId, parameterId });

                    Guid cppId = cpp != null ? cpp.cpp_id : Guid.NewGuid();
                    if (cpp == null)
                    {
                        await conn.ExecuteAsync(@"
                            insert into msa.control_process_parameters (cpp_id, control_id, process_id, parameter_id, is_active)
                            values (@cppId, @controlId, @processId, @parameterId, true)",
                            new { cppId, controlId, processId, parameterId });
                    }

                    // 6. Update Due Dates
                    if (isVariable)
                    {
                        await conn.ExecuteAsync(@"
                            update msa.control_process_parameters
                            set next_due_date_grr = @dueDate,
                                next_due_date_linearity = @dueDate,
                                next_due_date_stability = @dueDate,
                                next_due_date = @dueDate
                            where cpp_id = @cppId",
                            new { cppId, dueDate });
                    }
                    else
                    {
                        await conn.ExecuteAsync(@"
                            update msa.control_process_parameters
                            set next_due_date_attribute = @dueDate,
                                next_due_date = @dueDate
                            where cpp_id = @cppId",
                            new { cppId, dueDate });
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Migration execution error: {ex.Message}");
            }
        }
    }
}