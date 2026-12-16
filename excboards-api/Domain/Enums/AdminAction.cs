namespace Domain.Enums;

public enum AdminAction
{
    BanUser,
    UnbanUser,
    ForceLogout,
    GrantAdmin,
    RevokeAdmin,
    EditBoardOverview,
    EditBoardScene,
    PublishBoard,
    UnpublishBoard,
    DeleteBoard,
    RestoreBoard,
    TransferBoard,
    AddCollaborator,
    UpdateCollaborator,
    RemoveCollaborator,
}

public enum AuditTargetType
{
    User,
    Board,
}
