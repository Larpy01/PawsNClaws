-- Creates sample attendance for the active business roster, including Managers and Business Admins.
-- Run in SQL Server on the local PawsNClaws_LocalDB database. Preview is the default.
-- Before applying, review the proposed sample rows and set @Commit = 1 and @RecorderEmail to
-- the email of the active Business Admin authorizing the import. Sample records can affect payroll.
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
SET IMPLICIT_TRANSACTIONS OFF;

IF DB_NAME() <> N'PawsNClaws_LocalDB'
    THROW 52100, 'Select PawsNClaws_LocalDB.', 1;
IF @@TRANCOUNT <> 0
    THROW 52101, 'Use a fresh session without an open transaction.', 1;

DECLARE @Commit bit = 0;
DECLARE @RecorderEmail nvarchar(256) = NULL;
DECLARE @FirstDate date = DATEFROMPARTS(2026, 1, 1);
DECLARE @RecordedAtUtc datetime2(7) = SYSUTCDATETIME();
DECLARE @Today date = CONVERT(date, DATEADD(hour, 8, @RecordedAtUtc));
DECLARE @YearEnd date = DATEFROMPARTS(2026, 12, 31);
DECLARE @LastDate date = CASE WHEN @Today < @YearEnd THEN @Today ELSE @YearEnd END;
DECLARE @Monday date = DATEFROMPARTS(2025, 12, 29);
DECLARE @RecorderId uniqueidentifier;
DECLARE @Inserted int = 0;

IF @LastDate < @FirstDate
    THROW 52102, 'No 2026 Manila dates are available yet.', 1;

DECLARE @Missing table
(
    EmployeeId uniqueidentifier NOT NULL,
    [Date] date NOT NULL,
    Status int NOT NULL,
    PRIMARY KEY (EmployeeId, [Date])
);
DECLARE @Roster table (EmployeeId uniqueidentifier PRIMARY KEY, IsManager bit NOT NULL);

BEGIN TRANSACTION;

IF @Commit = 1
BEGIN
    SELECT @RecorderId = staff.Id
    FROM dbo.AspNetUsers staff WITH (UPDLOCK,HOLDLOCK)
    WHERE staff.IsActive = 1
      AND staff.NormalizedEmail = UPPER(TRIM(@RecorderEmail))
      AND EXISTS (
        SELECT 1 FROM dbo.AspNetUserRoles membership JOIN dbo.AspNetRoles role ON role.Id = membership.RoleId
        WHERE membership.UserId = staff.Id AND role.NormalizedName = N'ADMIN'
      )
      AND NOT EXISTS (
        SELECT 1 FROM dbo.AspNetUserRoles membership JOIN dbo.AspNetRoles role ON role.Id = membership.RoleId
        WHERE membership.UserId = staff.Id AND role.NormalizedName = N'SUPERADMIN'
      );
    IF @@ROWCOUNT <> 1 OR @RecorderId IS NULL
        THROW 52103, 'Set @RecorderEmail to the email of one active Business Admin.', 1;
END;

-- Match the Attendance screen: active users, excluding technical Super Admin accounts.
INSERT @Roster (EmployeeId, IsManager)
SELECT staff.Id, CASE WHEN EXISTS (
    SELECT 1 FROM dbo.AspNetUserRoles membership JOIN dbo.AspNetRoles role ON role.Id = membership.RoleId
    WHERE membership.UserId = staff.Id AND role.NormalizedName = N'MANAGER'
) THEN 1 ELSE 0 END
FROM dbo.AspNetUsers staff WITH (HOLDLOCK)
WHERE staff.IsActive = 1
AND NOT EXISTS (
    SELECT 1 FROM dbo.AspNetUserRoles membership WITH (HOLDLOCK) JOIN dbo.AspNetRoles role ON role.Id = membership.RoleId
    WHERE membership.UserId = staff.Id AND role.NormalizedName = N'SUPERADMIN'
);
IF NOT EXISTS (SELECT 1 FROM @Roster)
    THROW 52104, 'There are no active staff on the attendance roster.', 1;

-- Demo assumption: Monday–Friday Worked (1), Saturday–Sunday DayOff (3).
-- Preserve every saved record, including real absences and manually entered days off.
WITH Calendar AS (
    SELECT @FirstDate AS [Date]
    UNION ALL
    SELECT DATEADD(day, 1, [Date]) FROM Calendar WHERE [Date] < @LastDate
)
INSERT @Missing (EmployeeId, [Date], Status)
SELECT staff.EmployeeId, calendar.[Date],
    CASE WHEN DATEDIFF(day, @Monday, calendar.[Date]) % 7 < 5 THEN 1 ELSE 3 END
FROM @Roster staff CROSS JOIN Calendar calendar
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.EmployeeAttendance saved WITH (UPDLOCK,HOLDLOCK)
    WHERE saved.EmployeeId = staff.EmployeeId AND saved.[Date] = calendar.[Date]
)
OPTION (MAXRECURSION 366);

IF @Commit = 1
BEGIN
    -- The value is the actual UTC import timestamp, separate from the sample attendance date.
    INSERT dbo.EmployeeAttendance (EmployeeId, [Date], Status, RecordedBy, RecordedAtUtc, Revision)
    SELECT EmployeeId, [Date], Status, @RecorderId, @RecordedAtUtc, NEWID()
    FROM @Missing;
    SET @Inserted = @@ROWCOUNT;
    IF @Inserted <> (SELECT COUNT(*) FROM @Missing)
        THROW 52105, 'Inserted attendance did not reconcile with the candidate rows.', 1;
    COMMIT TRANSACTION;
END
ELSE
    ROLLBACK TRANSACTION;

SELECT @FirstDate AS FirstManilaDate,
    @LastDate AS LastManilaDate,
    (SELECT COUNT(*) FROM @Roster) AS ActiveEmployees,
    (SELECT COUNT(*) FROM @Roster WHERE IsManager = 1) AS Managers,
    (SELECT COUNT(*) FROM @Roster) * (DATEDIFF(day, @FirstDate, @LastDate) + 1)
        - (SELECT COUNT(*) FROM @Missing) AS ExistingRecordsPreserved,
    (SELECT COUNT(*) FROM @Missing WHERE Status = 1) AS SampleWorked,
    (SELECT COUNT(*) FROM @Missing WHERE Status = 3) AS SampleDaysOff,
    @Inserted AS RowsInserted;
