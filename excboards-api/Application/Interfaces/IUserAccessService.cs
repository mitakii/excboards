namespace Application.Interfaces;


public sealed record UserAccessState(bool Exists, bool IsAdmin, bool IsBanned)
{
    public static readonly UserAccessState None = new(false, false, false);
}

public interface IUserAccessService
{
    Task<UserAccessState> GetAsync(Guid userId);
    Task InvalidateAsync(Guid userId);
}
