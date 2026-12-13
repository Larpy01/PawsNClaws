-- Run with sqlcmd -b -d PawsNClaws_Demo2026 -v DemoCommit=0 for a rolled-back preview.
-- Pass DemoCommit=1 to save changes to the isolated demo database.
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() <> N'PawsNClaws_Demo2026'
    THROW 50001, 'This script can run only against PawsNClaws_Demo2026.', 1;

DECLARE @Mode nvarchar(12) = N'$(DemoCommit)';
IF @Mode NOT IN (N'0', N'1')
    THROW 50002, 'Set the sqlcmd DemoCommit variable to 0 or 1.', 1;

DECLARE @Staff TABLE
(
    Id uniqueidentifier PRIMARY KEY,
    OriginalLastName nvarchar(100) NOT NULL,
    FirstName nvarchar(100) NOT NULL,
    LastName nvarchar(100) NOT NULL
);

-- These are the fixture IDs and aliases in Rename-QaStaff.sql.
INSERT @Staff (Id, OriginalLastName, FirstName, LastName)
VALUES
    ('d4a0204d-7cc2-4869-a1d7-4142b94490fe', N'Access-Cashier-3c725050', N'Isabel', N'Santos'),
    ('e7d51a09-5c25-4f25-91d6-285fe9aeae81', N'Access-Groomer-3c725050', N'Marco', N'Bautista'),
    ('10bc8b4c-babe-43a1-bc81-2f8202e480d8', N'Access-InventoryStaff-3c725050', N'Ana', N'Soriano'),
    ('14a2380b-aabf-492c-b9cc-aed20751164f', N'Access-Manager-3c725050', N'Rafael', N'Dizon'),
    ('ceb5a03c-c24e-4017-8774-c880b370f9ad', N'Cashier FE24C74B', N'Clara', N'Aquino'),
    ('c3cab8ca-daf9-484a-bb41-b85631109a38', N'Cashier-eddf5926', N'Miguel', N'Fernandez'),
    ('3ec88185-cfae-4e07-b819-05c79c713b90', N'Groomer-eddf5926', N'Sofia', N'Del Rosario'),
    ('8ea2a912-7ffa-4e7b-804c-b3d290059c6a', N'InventoryStaff-eddf5926', N'Paolo', N'Cruz'),
    ('f5be45ac-cdc4-49b0-b5b8-17b3068d3a9b', N'Manager-eddf5926', N'Beatriz', N'Garcia'),
    ('957f64ac-069a-4946-9862-c848e7537405', N'Module-Cashier-8f81e6b6', N'Lucas', N'Ramos'),
    ('a822aad8-8e47-4140-841d-a36311f85f1f', N'Module-Groomer-8f81e6b6', N'Maya', N'Velasco'),
    ('db7c8157-64fc-418f-9740-8783d060bafb', N'Module-InventoryStaff-8f81e6b6', N'Emilio', N'Salazar'),
    ('642c4d92-dd88-40c9-afdf-11f38bd6eb96', N'Module-Manager-8f81e6b6', N'Alina', N'Domingo'),
    ('d518b8b4-7a8a-4bf4-87c2-31d03d37aba1', N'Payroll-Cashier-489b1484', N'Jose', N'Manalo'),
    ('3ad3f579-f100-4db9-b770-6c7d3cf39896', N'Payroll-Cashier-845d94ae', N'Lara', N'Flores'),
    ('7edf901c-3e1f-4c27-b46c-074fc76463c3', N'Payroll-Manager-489b1484', N'Adrian', N'Castillo'),
    ('829d0f66-9955-413c-80d3-ca391d114e02', N'Payroll-Manager-845d94ae', N'Celina', N'Rivera'),
    ('1f1acf7d-0b26-4372-8c75-e5536f88a82a', N'Roles-Cashier-b07343c3', N'Julia', N'Morales'),
    ('19ea0f25-8d86-401c-a407-19f4c2be115d', N'Roles-Groomer-b07343c3', N'Gabriel', N'Torres'),
    ('d70c6ede-c46f-45ab-8bdf-423eef67f076', N'Roles-InventoryStaff-b07343c3', N'Teresa', N'De Leon'),
    ('19c57c6d-ee9e-4535-b1d3-095013b74d2a', N'Roles-Manager-b07343c3', N'Nina', N'Navarro');

DECLARE @Changes TABLE (RecordType nvarchar(10), RecordId uniqueidentifier, PreviousName nvarchar(201), DemoName nvarchar(201));

BEGIN TRANSACTION;

UPDATE employee
SET FirstName = fixture.FirstName, LastName = fixture.LastName, ConcurrencyStamp = CONVERT(nvarchar(36), NEWID())
OUTPUT N'Staff', inserted.Id, CONCAT(deleted.FirstName, N' ', deleted.LastName), CONCAT(inserted.FirstName, N' ', inserted.LastName) INTO @Changes
FROM dbo.AspNetUsers AS employee
JOIN @Staff AS fixture ON fixture.Id = employee.Id
WHERE employee.NormalizedEmail LIKE N'QA.%@EXAMPLE.TEST'
  AND ((employee.FirstName = N'QA' AND employee.LastName = fixture.OriginalLastName)
    OR (employee.FirstName = N'QA_MARK ' + fixture.FirstName AND employee.LastName = fixture.LastName));

UPDATE employee
SET FirstName = fixture.FirstName, LastName = fixture.LastName, ConcurrencyStamp = CONVERT(nvarchar(36), NEWID())
OUTPUT N'Staff', inserted.Id, CONCAT(deleted.FirstName, N' ', deleted.LastName), CONCAT(inserted.FirstName, N' ', inserted.LastName) INTO @Changes
FROM dbo.AspNetUsers AS employee
JOIN (VALUES
    (N'QA-MANAGER@EXAMPLE.TEST', N'Manager', N'Marina', N'Villanueva'),
    (N'QA-CASHIER@EXAMPLE.TEST', N'Cashier', N'Noel', N'Mendoza'),
    (N'QA-SUPERADMIN@EXAMPLE.TEST', N'SuperAdmin', N'Elena', N'Aguilar')
) AS fixture (Email, OriginalLastName, FirstName, LastName) ON fixture.Email = employee.NormalizedEmail
WHERE employee.NormalizedUserName = fixture.Email AND employee.FirstName = N'QA' AND employee.LastName = fixture.OriginalLastName;

-- Replace names on the local copy only. The provisioned fixture email is from QaCustomerProvisioning.cs.
UPDATE customer
SET FirstName = N'Mara', LastName = N'Reyes', Version = NEWID()
OUTPUT N'Customer', inserted.Id, CONCAT(deleted.FirstName, N' ', deleted.LastName), CONCAT(inserted.FirstName, N' ', inserted.LastName) INTO @Changes
FROM dbo.CustomerRecords AS customer
WHERE UPPER(TRIM(customer.Email)) = N'QA-CUSTOMER@EXAMPLE.TEST'
  AND customer.FirstName = N'QA' AND customer.LastName = N'Customer';

-- Only explicit QA/demo labels on pets linked to that verified fixture are eligible.
UPDATE pet
SET Name = CASE WHEN pet.Species = N'Cat' THEN N'Mochi' ELSE N'Milo' END, Version = NEWID()
OUTPUT N'Pet', inserted.Id, deleted.Name, inserted.Name INTO @Changes
FROM dbo.PetRecords AS pet
JOIN dbo.CustomerRecords AS customer ON customer.Id = pet.CustomerId
WHERE UPPER(TRIM(customer.Email)) = N'QA-CUSTOMER@EXAMPLE.TEST'
  AND (pet.Name IN (N'QA', N'Demo Pet', N'Test Pet') OR pet.Name LIKE N'QA[ _-]%');

IF @Mode = N'1'
    COMMIT TRANSACTION;
ELSE
    ROLLBACK TRANSACTION;

SELECT CASE WHEN @Mode = N'1' THEN N'Committed' ELSE N'Preview rolled back' END AS Result,
    (SELECT COUNT(*) FROM @Changes WHERE RecordType = N'Staff') AS StaffRenamed,
    (SELECT COUNT(*) FROM @Changes WHERE RecordType = N'Customer') AS CustomersRenamed,
    (SELECT COUNT(*) FROM @Changes WHERE RecordType = N'Pet') AS PetsRenamed;
SELECT RecordType, RecordId, PreviousName, DemoName FROM @Changes ORDER BY RecordType, DemoName, RecordId;

