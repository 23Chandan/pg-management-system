namespace PgManagement.Api.Domain.Entities;

public interface ITenantEntity
{
    int PgOwnerId { get; set; }
    int PropertyId { get; set; }
}
