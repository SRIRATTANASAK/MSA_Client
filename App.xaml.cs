using System.Windows;
using OfficeOpenXml;

namespace MSA_Client
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
#pragma warning disable CS0618
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
#pragma warning restore CS0618

            base.OnStartup(e);
        }
    }
}