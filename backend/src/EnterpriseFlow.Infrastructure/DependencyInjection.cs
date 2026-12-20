using EnterpriseFlow.Application.Platform;
using EnterpriseFlow.Application.Organizations;
using EnterpriseFlow.Application.Requests;
using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Projects;
using EnterpriseFlow.Infrastructure.Persistence;
using EnterpriseFlow.Infrastructure.Repositories;
using EnterpriseFlow.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using EnterpriseFlow.Application.Tasks;
using EnterpriseFlow.Application.Audit;
namespace EnterpriseFlow.Infrastructure;
using EnterpriseFlow.Infrastructure.Messaging;
using EnterpriseFlow.Application.Notifications;
using EnterpriseFlow.Application.Reports;
using EnterpriseFlow.Infrastructure.Reports;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped<IUnitOfWork>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<IMembershipReader, MembershipReader>();
        services.AddScoped<IMemberRepository, MemberRepository>();
        services.AddScoped<IInvitationRepository, InvitationRepository>();
        services.AddScoped<IProjectRepository, ProjectRepository>();
        services.AddScoped<IProjectReader, ProjectReader>();
        services.AddScoped<ITaskRepository, TaskRepository>();
        services.AddScoped<ITaskReader, TaskReader>();
        services.AddScoped<IAttachmentRepository, AttachmentRepository>();
        services.AddScoped<IAttachmentReader, AttachmentReader>();
        services.AddScoped<IPlatformReader, PlatformReader>();
        services.AddScoped<IPlatformRepository, PlatformRepository>();
        services.AddScoped<IOrganizationStatusReader, OrganizationStatusReader>();
        services.AddScoped<IAdminOverviewReader, AdminOverviewReader>();
        services.AddScoped<ICommentRepository, CommentRepository>();
        services.AddScoped<ICommentReader, CommentReader>();
        services.AddScoped<ITaskHistoryReader, TaskHistoryReader>();
        services.AddScoped<IAuditLogReader, AuditLogReader>();
        services.AddScoped<ILeaveRequestRepository, LeaveRequestRepository>();
        services.AddScoped<ILeaveRequestReader, LeaveRequestReader>();
        services.AddScoped<IWorkflowRepository, WorkflowRepository>();
        services.AddScoped<IRequestPeople, RequestPeople>();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<INotificationReader, NotificationReader>();
        services.AddScoped<IDepartmentRepository, DepartmentRepository>();
        services.AddScoped<IDepartmentReader, DepartmentReader>();
        services.AddScoped<IReportReader, ReportReader>();
        services.AddSingleton<IReportExporter, ReportExporter>();
        services.AddSingleton<IReportCache, ReportCache>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddSingleton<OutboxDispatcher>();
        services.AddHostedService(sp => sp.GetRequiredService<OutboxDispatcher>());
        services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
        services.AddSingleton<IOneTimeTokenService, OneTimeTokenService>();
        return services;
    }
}