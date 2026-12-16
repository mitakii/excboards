namespace Application.Auth;

public class AdminOptions
{
    // Usernames added to the Admin role on API startup, idempotent
    public string[] SeedUsernames { get; set; } = [];
}
