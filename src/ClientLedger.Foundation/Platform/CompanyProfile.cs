namespace ClientLedger.Foundation.Platform;

public sealed class CompanyProfile
{
    public const string SettingsKey = "quote.companyProfile";

    public string CompanyName { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    public string TaxNumber { get; set; } = string.Empty;

    public string BankName { get; set; } = string.Empty;

    public string BankAccount { get; set; } = string.Empty;

    public string FooterNote { get; set; } = string.Empty;

    public string LogoPath { get; set; } = string.Empty;
}