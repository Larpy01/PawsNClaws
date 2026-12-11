using PawsNClaws.Infastructure.Identity.Local;

namespace PawsNClaws.Local.Models;

public sealed record WorkspaceLink(string Label, string Controller, string Action, string? Permission = null,
    string? Role = null, bool ManagementOnly = false, string? AdditionalPermission = null, string? Path = null);

public sealed record WorkspaceItem(string Icon, string Label, string Group, params WorkspaceLink[] Links);

public static class WorkspaceNavigation
{
    public static IReadOnlyList<WorkspaceItem> Employee { get; } =
    [
        new("dashboard", "Dashboard", "General", new WorkspaceLink("Dashboard", "Dashboard", "Index", Permissions.DashboardView)),
        new("queue", "Walk-in queue", "Front desk", new WorkspaceLink("Walk-in queue", "WalkInQueue", "Index", Permissions.CustomerRecordsManage)),
        new("calendar", "Appointments", "Front desk", new WorkspaceLink("Appointments", "GroomingAppointments", "Index", Permissions.CustomerRecordsManage)),
        new("mail", "Online grooming requests", "Front desk", new WorkspaceLink("Online grooming requests", "OnlineBookings", "Index", Permissions.CustomerRecordsManage)),
        new("users", "Customers & Pets", "Front desk", new WorkspaceLink("Customers & Pets", "Customers", "Index", Permissions.CustomerRecordsManage)),
        new("bag", "Retail", "Sales",
            new("Retail checkout", "RetailCheckout", "Index", Permissions.PosCreateSale, AdditionalPermission: Permissions.PosAccess),
            new("Sale history", "RetailCheckout", "Sales", Permissions.PosAccess)),
        new("bag", "Pickup orders", "Sales", new WorkspaceLink("Pickup orders", "PickupOrders", "Index", Permissions.PosAccess)),
        new("wallet", "Cash drawer", "Sales", new WorkspaceLink("Cash drawer", "CashDrawer", "Index", Permissions.PosAccess)),
        new("receipt", "Grooming bills", "Sales", new WorkspaceLink("Grooming bills", "VisitBilling", "Index", Permissions.PosAccess)),
        new("scissors", "Grooming", "Grooming",
            new("Grooming services", "GroomingCatalog", "Index", Permissions.GroomingCatalogManage),
            new("Packages & estimates", "GroomingPlanning", "Index", Permissions.GroomingCatalogManage),
            new("My grooming tasks", "GroomerTasks", "Index", Role: LocalRoles.Groomer)),
        new("logistics", "Off-site bookings", "Grooming", new WorkspaceLink("Off-site bookings", "OffsiteBookings", "Index", Permissions.GroomingCatalogManage)),
        new("box", "Inventory", "Inventory",
            new("Inventory", "Inventory", "Index", Permissions.InventoryView),
            new("Inventory alerts", "Inventory", "Alerts", Permissions.InventoryView, ManagementOnly: true)),
        new("bag", "Products", "Inventory", new WorkspaceLink("Products", "Products", "Index", Permissions.ProductsView)),
        new("chart", "Operations reports", "Administration", new WorkspaceLink("Operations reports", "OperationsReports", "Index", Permissions.ReportsView, ManagementOnly: true)),
        new("wallet", "Payroll", "Administration", new WorkspaceLink("Payroll", "Payroll", "Index", ManagementOnly: true)),
        new("calendar", "Attendance", "Administration", new WorkspaceLink("Attendance", "Attendance", "Index", ManagementOnly: true)),
        new("users", "Employees", "Administration",
            new WorkspaceLink("Employees", "Employees", "Index", Permissions.UsersView),
            new WorkspaceLink("Compensation and benefits", "EmployeeCompensation", "Index", Permissions.UsersView, LocalRoles.Admin)),
        new("history", "Employee audit log", "Administration", new WorkspaceLink("Employee audit log", "EmployeeAuditLogs", "Index", Permissions.UsersView, LocalRoles.Admin)),
        new("mail", "SMS delivery queue", "Administration", new WorkspaceLink("SMS delivery queue", "OperationsReports", "Sms", Permissions.ReportsView, ManagementOnly: true))
    ];

    public static IReadOnlyList<WorkspaceItem> Technical { get; } =
    [
        new("dashboard", "System Administration", "General",
            new WorkspaceLink("System Administration", "TechnicalDashboard", "Index", Permissions.TechnicalDashboardView)),
        new("users", "Employee directory", "Access",
            new WorkspaceLink("Employee directory", "TechnicalEmployees", "Index", Permissions.TechnicalDashboardView)),
        new("history", "Security & audit", "Access",
            new WorkspaceLink("Security & audit", "TechnicalConsole", "Audit", Permissions.TechnicalDashboardView)),
        new("chart", "System health", "Maintenance",
            new WorkspaceLink("System health", "TechnicalConsole", "Health", Permissions.TechnicalDashboardView)),
        new("box", "Backup & recovery", "Maintenance",
            new WorkspaceLink("Backup & recovery", "TechnicalConsole", "Backups", Permissions.TechnicalDashboardView)),
        new("mail", "Integrations", "Maintenance",
            new WorkspaceLink("Integrations", "TechnicalConsole", "Integrations", Permissions.TechnicalDashboardView))
    ];

    public static IReadOnlyList<WorkspaceLink> Create { get; } =
    [
        new("New appointment", "GroomingAppointments", "Choose", Permissions.CustomerRecordsManage, AdditionalPermission: Permissions.GroomingCatalogManage),
        new("Add walk-in", "WalkInQueue", "Index", Permissions.CustomerRecordsManage, Path: "~/WalkInQueue#add-walk-in"),
        new("Create payroll", "Payroll", "Form", Role: LocalRoles.Admin, Path: "~/Payroll/new"),
        new("Request payroll", "Payroll", "Form", Role: LocalRoles.Manager, Path: "~/Payroll/new"),
        new("Add customer", "Customers", "Owner", Permissions.CustomerRecordsManage, Path: "~/Customers/New"),
        new("Add product", "Products", "Create", Permissions.ProductsCreate),
        new("Add grooming service", "GroomingCatalog", "Edit", Permissions.GroomingCatalogManage, Path: "~/GroomingCatalog/New"),
        new("Start retail checkout", "RetailCheckout", "Index", Permissions.PosCreateSale, AdditionalPermission: Permissions.PosAccess)
    ];
}

public sealed record WorkspaceAccount(bool IsTechnical, string Name, string Email, string Initial);
