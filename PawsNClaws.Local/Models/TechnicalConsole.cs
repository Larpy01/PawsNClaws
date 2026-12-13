using PawsNClaws.Application.Features.Employees.DTOs;
using PawsNClaws.Infastructure.Features.Administration;

namespace PawsNClaws.Local.Models;

public sealed record TechnicalHealth(bool DatabaseConnected, string Version, long? AvailableStorage,
    DateTime? LatestBackup);

public sealed record TechnicalBackups(BackupHistory History, BackupJobHistory? Job, RecoveryVersions Versions);

public sealed record TechnicalAudit(TechnicalAuditFilter Filter, EmployeeAuditLogPageDto Log,
    IReadOnlyList<EmployeeDto> Accounts);
public sealed record TechnicalAuditFilter(Guid? Account, string? Event, DateOnly? From, DateOnly? Through);
