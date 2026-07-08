namespace MSA_Client;

public static class PasswordTool
{
    public static string Hash(string plain) => BCrypt.Net.BCrypt.HashPassword(plain);
}