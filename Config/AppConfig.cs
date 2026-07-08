using Npgsql;

namespace MSA_Client.Config;

public static class AppConfig
{
    public static string ConnectionString
    {
        get
        {
            var csb = new NpgsqlConnectionStringBuilder
            {
                Host = "localhost",
                Port = 5432,
                Database = "msa_db",
                Username = "msa_app",
                Password = "Luob]Luo;]33241047",
                SearchPath = "msa",
                Pooling = true,
                MaxPoolSize = 50
            };
            return csb.ConnectionString;
        }
    }

    // ✅ ตั้งค่า SMTP (ใส่ของจริงของบริษัทพี่ตรงนี้)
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
}