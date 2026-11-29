using PawsNClaws.Application.Features.Employees.DTOs;
using PawsNClaws.Application.Features.Notifications;
using PawsNClaws.Infastructure.Features.Administration;

namespace PawsNClaws.Local.Models;

public sealed record TechnicalHealth(bool DatabaseConnected, string Version, long? AvailableStorage,
    DateTime? LatestBackup);

public sealed record TechnicalIntegrations(bool SmsEnabled, IReadOnlyList<SmsQueueRow> Sms);

public sealed record TechnicalBackups(BackupHistory History, BackupJobHistory? Job, RecoveryVersions Versions);

public sealed record TechnicalAudit(TechnicalAuditFilter Filter, EmployeeAuditLogPageDto Log,
    IReadOnlyList<EmployeeDto> Accounts);
public sealed record TechnicalAuditFilter(Guid? Account, string? Event, DateOnly? From, DateOnly? Through);
