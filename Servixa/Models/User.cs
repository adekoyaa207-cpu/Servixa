namespace Servixa.Models.Data;

public class User

{
    public int Id { get; set; }

    public string Name { get; set; } = "";
    public string Email { get; set; } = ""; 
    public string Password { get; set; } = "";
    public string Role { get; set; } = "";

    // 🔥 ADD THESE (THIS FIXES YOUR ERRORS)
    public int StrikeCount { get; set; } = 0;
    public int TrustScore { get; set; } = 0;
    public bool IsBanned { get; set; } = false;
    public string ProfileImageUrl { get; set; } = "/images/default.png";
    public decimal WalletBalance { get; set; } = 0;
    public string State { get; set; } = "";
    public string LGA { get; set; } = "";
    public string Area { get; set; } = "";
    public string Skill { get; set; } = ""; // e.g. "Plumber", "Electrician"
    public string Bio { get; set; } = "";
    public string Gender { get; set; } = "";
    public string Phone { get; set; } = "";
    public bool IsPrivate { get; set; } = false;
    public string Website { get; set; } = "";
    public int FlagCount { get; set; } = 0;
    public bool IsDmRestricted { get; set; } = false;
    public DateTime? DmRestrictedUntil { get; set; } = null;
    public bool IsSuspended { get; set; } = false;
    public string SuspensionReason { get; set; } = "";
    public string Username { get; set; } = "";
    public double? Latitude { get; set; } = null;
    public double? Longitude { get; set; } = null;
    public string LocationName { get; set; } = "";
    public bool IsVerified { get; set; } = false;
    public DateTime? VerifiedUntil { get; set; } = null;
    public bool IsAvailable { get; set; } = false;
}