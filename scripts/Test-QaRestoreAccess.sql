-- Run in SSMS on the IIS site's SQL Server instance using a SQL administrator login.
-- Reads the newest QA backup and checks it under the IIS identity. No restore is run.
USE [master];
SET NOCOUNT ON;

IF SUSER_ID(N'IIS APPPOOL\PawsNClaws-QA') IS NULL
    THROW 50001, 'The QA app pool login was not found. Confirm the IIS app pool and SQL Server instance.', 1;

DECLARE @backupPath nvarchar(260);
DECLARE @position int;
SELECT TOP (1) @backupPath = f.physical_device_name, @position = b.position
FROM msdb.dbo.backupset AS b
JOIN msdb.dbo.backupmediaset AS m ON m.media_set_id = b.media_set_id
JOIN msdb.dbo.backupmediafamily AS f ON f.media_set_id = m.media_set_id
WHERE b.database_name = N'PawsNClaws_QA'
  AND b.name = N'Paws N'' Claws Maintenance full backup'
  AND b.type = 'D' AND b.is_copy_only = 1 AND b.has_backup_checksums = 1 AND b.is_damaged = 0
  AND b.backup_finish_date IS NOT NULL AND m.media_family_count = 1 AND f.device_type = 2 AND f.mirror = 0
ORDER BY b.backup_finish_date DESC, b.backup_set_id DESC;

IF @backupPath IS NULL
    THROW 50002, 'No full QA backup created through Maintenance was found.', 1;

DECLARE @step nvarchar(30) = N'RESTORE FILELISTONLY';
EXECUTE AS LOGIN = 'IIS APPPOOL\PawsNClaws-QA';
BEGIN TRY
    SELECT SUSER_SNAME() AS CheckedLogin,
        HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'CREATE DATABASE') AS CanCreateDatabaseInMaster,
        HAS_PERMS_BY_NAME(NULL, NULL, 'CREATE ANY DATABASE') AS CanCreateAnyDatabase,
        HAS_PERMS_BY_NAME(NULL, NULL, 'ALTER ANY DATABASE') AS CanAlterAnyDatabase;
    RESTORE FILELISTONLY FROM DISK = @backupPath WITH FILE = @position;
    SET @step = N'RESTORE VERIFYONLY';
    RESTORE VERIFYONLY FROM DISK = @backupPath WITH FILE = @position, CHECKSUM;
END TRY
BEGIN CATCH
    REVERT;
    PRINT CONCAT(N'Failed step: ', @step);
    THROW;
END CATCH;
REVERT;
SELECT N'Backup metadata and checksum verified under the IIS login.' AS Result;
