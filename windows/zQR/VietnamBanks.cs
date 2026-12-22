namespace ZQR;

/// <summary>Mã BIN của các ngân hàng trong mạng NAPAS, dùng để đọc VietQR.</summary>
static class VietnamBanks
{
    public static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string>
    {
        ["970400"] = "Saigonbank",
        ["970403"] = "Sacombank",
        ["970405"] = "Agribank",
        ["970407"] = "Techcombank",
        ["970409"] = "Bac A Bank",
        ["970412"] = "PVcomBank",
        ["970415"] = "VietinBank",
        ["970416"] = "ACB",
        ["970418"] = "BIDV",
        ["970419"] = "NCB",
        ["970422"] = "MB Bank",
        ["970423"] = "TPBank",
        ["970424"] = "Shinhan Bank",
        ["970425"] = "ABBANK",
        ["970426"] = "MSB",
        ["970427"] = "VietABank",
        ["970428"] = "Nam A Bank",
        ["970429"] = "SCB",
        ["970430"] = "PGBank",
        ["970431"] = "Eximbank",
        ["970432"] = "VPBank",
        ["970433"] = "VietBank",
        ["970436"] = "Vietcombank",
        ["970437"] = "HDBank",
        ["970438"] = "BaoViet Bank",
        ["970440"] = "SeABank",
        ["970441"] = "VIB",
        ["970443"] = "SHB",
        ["970448"] = "OCB",
        ["970449"] = "LPBank",
        ["970452"] = "Kienlongbank",
        ["970454"] = "BVBank",
        ["546034"] = "Cake by VPBank",
        ["963388"] = "Timo",
    };
}
