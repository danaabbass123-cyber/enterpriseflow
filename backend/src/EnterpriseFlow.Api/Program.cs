using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using EnterpriseFlow.Api.Auth;
using EnterpriseFlow.Api.Endpoints;
using EnterpriseFlow.Api.Realtime; // Day 11 part 3
using EnterpriseFlow.Api.Tenancy;
using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Auth;
using EnterpriseFlow.Application.Notifications;
using EnterpriseFlow.Application.Organizations;
using EnterpriseFlow.Application.Projects;
using EnterpriseFlow.Application.Reports;
using EnterpriseFlow.Application.Requests;
using EnterpriseFlow.Application.Tasks;
using EnterpriseFlow.Infrastructure;
using EnterpriseFlow.Infrastructure.Messaging;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using EnterpriseFlow.Infrastructure.Storage;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Connection string 'Default' is missing.");

var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>()
    ?? throw new InvalidOperationException("The 'Jwt' settings are missing.");
if (jwt.SigningKey.Length < 32)
    throw new InvalidOperationException("Jwt:SigningKey is missing or shorter than 32 characters.");

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddHttpContextAccessor();
builder.Services.AddInfrastructure(connectionString);
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>();

// Tenancy (Concept 1)
builder.Services.AddScoped<TenantContext>();
builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
builder.Services.AddScoped<ICurrentUser, CurrentUser>();

// Auth
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
builder.Services.AddSingleton<ITokenService, JwtTokenService>();
builder.Services.AddScoped<AuthTokenIssuer>();
builder.Services.AddScoped<RegisterUserHandler>();
builder.Services.AddScoped<LoginUserHandler>();
builder.Services.AddScoped<RefreshSessionHandler>();
builder.Services.AddScoped<LogoutHandler>();

// Organizations and members
builder.Services.AddScoped<CreateOrganizationHandler>();
builder.Services.AddScoped<InviteMemberHandler>();
builder.Services.AddScoped<AcceptInvitationHandler>();
builder.Services.AddScoped<ChangeMemberRoleHandler>();
builder.Services.AddScoped<RemoveMemberHandler>();
builder.Services.AddScoped<DepartmentHandlers>();
builder.Services.AddScoped<ReportHandlers>();

// Day 12: the report cache. Redis when a "Redis" connection string exists (Development),
// otherwise an in-memory cache (the tests). abortConnect=false: the API starts even if Redis is down.
var redisConnection = builder.Configuration.GetConnectionString("Redis");
if (string.IsNullOrWhiteSpace(redisConnection))
    builder.Services.AddDistributedMemoryCache();
else
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = $"{redisConnection},abortConnect=false,connectTimeout=1000,syncTimeout=1000";
        options.InstanceName = "enterpriseflow:";
    });

// Projects
builder.Services.AddScoped<CreateProjectHandler>();
builder.Services.AddScoped<UpdateProjectHandler>();
builder.Services.AddScoped<DeleteProjectHandler>();

// Tasks and comments
builder.Services.AddScoped<CreateTaskHandler>();
builder.Services.AddScoped<UpdateTaskHandler>();
builder.Services.AddScoped<AddCommentHandler>();
builder.Services.AddScoped<EditCommentHandler>();
builder.Services.AddScoped<AttachmentHandlers>();

// Day 13: file storage. Azure Blob Storage (Azurite locally) when a "Blobs" connection string exists.
// In-memory only for tests and experiments, NEVER in Production (the files would vanish on every restart).
var blobConnection = builder.Configuration.GetConnectionString("Blobs");
if (!string.IsNullOrWhiteSpace(blobConnection))
    builder.Services.AddSingleton<IFileStorage>(_ => BlobFileStorage.Create(blobConnection));
else if (builder.Environment.IsProduction())
    throw new InvalidOperationException("Connection string 'Blobs' is missing.");
else
    builder.Services.AddSingleton<IFileStorage, InMemoryFileStorage>();

// Requests and approvals
builder.Services.AddScoped<LeaveRequestHandlers>();
builder.Services.AddScoped<SetManagerHandler>();
builder.Services.AddScoped<PublishWorkflowHandler>();

// Notifications and email
builder.Services.AddScoped<NotificationHandlers>();
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.Configure<OutboxOptions>(builder.Configuration.GetSection("Outbox"));

// Day 11 part 3: realtime (SignalR)
builder.Services.AddSignalR();
builder.Services.AddSingleton<IRealtimeNotifier, SignalRNotifier>();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        // Day 11 part 3: browsers cannot put an Authorization header on a WebSocket.
        // For the hub ONLY, accept ?access_token=...
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"].ToString();
                if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                    context.Token = token;
                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthentication();                          // 1. who are you?
app.UseMiddleware<TenantResolutionMiddleware>();  // 2. which organization, verified?
app.UseAuthorization();                           // 3. what may you do?
app.UseRateLimiter();

app.MapHealthChecks("/health");
app.MapAuthEndpoints();
app.MapOrganizationEndpoints();
app.MapMemberEndpoints();
app.MapDepartmentEndpoints();
app.MapReportEndpoints();
app.MapProjectEndpoints();
app.MapTaskEndpoints();
app.MapCommentEndpoints();
app.MapAttachmentEndpoints();
app.MapHistoryEndpoints();
app.MapRequestEndpoints();
app.MapNotificationEndpoints();
app.MapHub<NotificationsHub>("/hubs/notifications"); // Day 11 part 3
app.MapGet("/api/me", (ClaimsPrincipal user) => Results.Ok(new
{
    id = user.FindFirstValue("sub"),
    email = user.FindFirstValue("email"),
    name = user.FindFirstValue("name")
})).RequireAuthorization();

app.Run();

public partial class Program;