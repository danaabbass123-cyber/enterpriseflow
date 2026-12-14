using System.Reflection;
using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Application.Notifications;
using EnterpriseFlow.Domain.Audit;
using EnterpriseFlow.Domain.Common;
using EnterpriseFlow.Domain.Notifications;
using EnterpriseFlow.Domain.Organizations;
using EnterpriseFlow.Domain.Projects;
using EnterpriseFlow.Domain.Requests;
using EnterpriseFlow.Domain.Tasks;
using EnterpriseFlow.Domain.Users;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace EnterpriseFlow.Infrastructure.Persistence;

public class AppDbContext(
    DbContextOptions<AppDbContext> options,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IRealtimeNotifier realtime)
    : DbContext(options), IUnitOfWork
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrganizationMember> OrganizationMembers => Set<OrganizationMember>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<TaskComment> TaskComments => Set<TaskComment>();
    public DbSet<CommentMention> CommentMentions => Set<CommentMention>();
    public DbSet<TaskActivity> TaskActivities => Set<TaskActivity>();
    public DbSet<AuditEntry> AuditLogs => Set<AuditEntry>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<ApprovalAction> ApprovalActions => Set<ApprovalAction>();
    public DbSet<WorkflowDefinition> WorkflowDefinitions => Set<WorkflowDefinition>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    // Read by the tenant filter on EVERY query.
    // No verified organization (null) = the filter matches nothing. Safe by default.
    private Guid? CurrentOrganizationId => tenantContext.OrganizationId;

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        var now = DateTime.UtcNow;
        var actorId = currentUser.UserIdOrNull;

        // Day 8: history + audit. Day 11: notifications + email outbox. All saved in the SAME transaction.
        var records = ChangeRecorder.CreateRecords(ChangeTracker, actorId, now);
        records.AddRange(await NotificationRecorder.CreateRecordsAsync(this, actorId, now, cancellationToken));

        // Day 11: who must hear about this save? Decided BEFORE saving (afterwards every entry is "Unchanged").
        var events = RealtimeEvents.Collect(ChangeTracker, records);
        AddRange(records);

        int saved;
        try
        {
            saved = await base.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Concept 6 + Concept 4: translate EF Core's conflict into the Application's own exception.
            throw new ConcurrencyConflictException();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            // A unique index refused a duplicate (2601/2627 are SQL Server's "duplicate key" errors).
            throw new DuplicateKeyException();
        }

        // AFTER the commit only: never announce something that was not saved. Best effort: a lost push is fine.
        if (events.Count > 0)
        {
            try
            {
                await realtime.PublishAsync(events, CancellationToken.None);
            }
            catch (Exception)
            {
                // A push failing must never fail a change that is already saved.
            }
        }

        return saved;
    }

    // Every DateTime we save is UTC; this makes EF Core say so when reading it back (the "Z" in the JSON).
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Concept 1: add "WHERE OrganizationId = @current" to every ITenantOwned entity.
        var applyFilter = typeof(AppDbContext).GetMethod(nameof(ApplyTenantFilter), BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(ITenantOwned).IsAssignableFrom(entityType.ClrType))
                applyFilter.MakeGenericMethod(entityType.ClrType).Invoke(this, [modelBuilder]);
        }
    }

    private void ApplyTenantFilter<TEntity>(ModelBuilder modelBuilder) where TEntity : class, ITenantOwned =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(
            e => EF.Property<Guid>(e, nameof(ITenantOwned.OrganizationId)) == CurrentOrganizationId);
}

public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));