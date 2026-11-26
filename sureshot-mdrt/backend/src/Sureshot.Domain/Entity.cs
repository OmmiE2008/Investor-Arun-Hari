namespace Sureshot.Domain;

/// <summary>Base for every table: time-ordered UUID primary key.</summary>
public abstract class Entity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
}
