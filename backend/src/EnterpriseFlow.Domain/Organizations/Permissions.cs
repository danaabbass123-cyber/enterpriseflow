namespace EnterpriseFlow.Domain.Organizations;

public static class Permissions
{
    public const string OrgManage = "org.manage";
    public const string MembersInvite = "members.invite";
    public const string MembersManage = "members.manage";
    public const string ProjectsCreate = "projects.create";
    public const string ProjectsUpdate = "projects.update";
    public const string ProjectsDelete = "projects.delete";
    public const string TasksCreate = "tasks.create";
    public const string TasksAssign = "tasks.assign";
    public const string TasksUpdate = "tasks.update";
    public const string CommentsCreate = "comments.create";
    public const string RequestsSubmit = "requests.submit";
    public const string RequestsApprove = "requests.approve";
    public const string WorkflowsManage = "workflows.manage";
    public const string ReportsView = "reports.view";
    public const string AuditView = "audit.view";

    public static readonly IReadOnlyList<string> All =
    [
        OrgManage, MembersInvite, MembersManage,
        ProjectsCreate, ProjectsUpdate, ProjectsDelete,
        TasksCreate, TasksAssign, TasksUpdate, CommentsCreate,
        RequestsSubmit, RequestsApprove, WorkflowsManage,
        ReportsView, AuditView
    ];
}