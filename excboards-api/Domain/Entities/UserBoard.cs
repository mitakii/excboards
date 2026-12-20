namespace Domain.Entities;

public class UserBoard
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public bool IsPublished { get; set; }
    public DateTime? PublishedAt { get; set; }
    public bool RealtimeEnabled { get; set; }
    public DateTime Created { get; set; }
    public DateTime Updated { get; set; }
    public DateTime? DeletedAt { get; set; }
    public long BoardHash { get; set; }
    
    public string Name { get; set; }
    public string NormalizedName { get; set; }
    public string Description { get; set; }

    public List<BoardLike> BoardLikes { get; set; }
    public List<BoardBookmark> BoardBookmarks { get; set; }
    public ICollection<Tag> Tags { get; set; } =  new HashSet<Tag>();
    public ICollection<BoardThumbnail> BoardThumbnails { get; set; } =  new HashSet<BoardThumbnail>();
    public ICollection<BoardCollaborator> Collaborators { get; set; } = new List<BoardCollaborator>();
}
