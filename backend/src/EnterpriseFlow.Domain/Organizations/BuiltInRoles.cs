namespace EnterpriseFlow.Domain.Organizations;

public static class BuiltInRoles
{
    public static readonly Guid OwnerId = new("00000000-0000-0000-0000-000000000001");
    public static readonly Guid AdminId = new("00000000-0000-0000-0000-000000000002");
    public static readonly Guid ProjectManagerId = new("00000000-0000-0000-0000-000000000003");
    public static readonly Guid MemberId = new("00000000-0000-0000-0000-000000000004");
    public static readonly Guid ApproverId = new("00000000-0000-0000-0000-000000000005");

    public static readonly IReadOnlyList<(Guid Id, string Name, string[] PermissionCodes)> All =
    [
        (OwnerId, "Owner", Permissions.All.ToArray()),
        (AdminId, "Admin", Permissions.All.ToArray()),
        (ProjectManagerId, "Project manager",
        [
            Permissions.ProjectsCreate, Permissions.ProjectsUpdate, Permissions.ProjectsDelete,
            Permissions.TasksCreate, Permissions.TasksAssign, Permissions.TasksUpdate,
            Permissions.CommentsCreate, Permissions.RequestsSubmit, Permissions.ReportsView
        ]),
        (MemberId, "Member",
        [
            Permissions.TasksUpdate, Permissions.CommentsCreate, Permissions.RequestsSubmit
        ]),
        (ApproverId, "Approver",
        [
            Permissions.CommentsCreate, Permissions.RequestsSubmit,
            Permissions.RequestsApprove, Permissions.ReportsView
        ])
    ];
}