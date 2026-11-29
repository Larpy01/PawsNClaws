-- Run in SSMS with PawsNClaws_QA selected. Only the listed test accounts are eligible.
SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() <> N'PawsNClaws_QA'
    THROW 50001, 'Select PawsNClaws_QA before running this script.', 1;

DECLARE @Names TABLE
(
    UserId uniqueidentifier PRIMARY KEY,
    PreviousLastName nvarchar(100) NOT NULL,
    FirstName nvarchar(100) NOT NULL,
    LastName nvarchar(100) NOT NULL
);

INSERT @Names (UserId, PreviousLastName, FirstName, LastName)
VALUES
    ('d4a0204d-7cc2-4869-a1d7-4142b94490fe', N'Access-Cashier-3c725050', N'QA_MARK Isabel', N'Santos'),
    ('e7d51a09-5c25-4f25-91d6-285fe9aeae81', N'Access-Groomer-3c725050', N'QA_MARK Marco', N'Bautista'),
    ('10bc8b4c-babe-43a1-bc81-2f8202e480d8', N'Access-InventoryStaff-3c725050', N'QA_MARK Ana', N'Soriano'),
    ('14a2380b-aabf-492c-b9cc-aed20751164f', N'Access-Manager-3c725050', N'QA_MARK Rafael', N'Dizon'),
    ('ceb5a03c-c24e-4017-8774-c880b370f9ad', N'Cashier FE24C74B', N'QA_MARK Clara', N'Aquino'),
    ('c3cab8ca-daf9-484a-bb41-b85631109a38', N'Cashier-eddf5926', N'QA_MARK Miguel', N'Fernandez'),
    ('3ec88185-cfae-4e07-b819-05c79c713b90', N'Groomer-eddf5926', N'QA_MARK Sofia', N'Del Rosario'),
    ('8ea2a912-7ffa-4e7b-804c-b3d290059c6a', N'InventoryStaff-eddf5926', N'QA_MARK Paolo', N'Cruz'),
    ('f5be45ac-cdc4-49b0-b5b8-17b3068d3a9b', N'Manager-eddf5926', N'QA_MARK Beatriz', N'Garcia'),
    ('957f64ac-069a-4946-9862-c848e7537405', N'Module-Cashier-8f81e6b6', N'QA_MARK Lucas', N'Ramos'),
    ('a822aad8-8e47-4140-841d-a36311f85f1f', N'Module-Groomer-8f81e6b6', N'QA_MARK Maya', N'Velasco'),
    ('db7c8157-64fc-418f-9740-8783d060bafb', N'Module-InventoryStaff-8f81e6b6', N'QA_MARK Emilio', N'Salazar'),
    ('642c4d92-dd88-40c9-afdf-11f38bd6eb96', N'Module-Manager-8f81e6b6', N'QA_MARK Alina', N'Domingo'),
    ('d518b8b4-7a8a-4bf4-87c2-31d03d37aba1', N'Payroll-Cashier-489b1484', N'QA_MARK Jose', N'Manalo'),
    ('3ad3f579-f100-4db9-b770-6c7d3cf39896', N'Payroll-Cashier-845d94ae', N'QA_MARK Lara', N'Flores'),
    ('7edf901c-3e1f-4c27-b46c-074fc76463c3', N'Payroll-Manager-489b1484', N'QA_MARK Adrian', N'Castillo'),
    ('829d0f66-9955-413c-80d3-ca391d114e02', N'Payroll-Manager-845d94ae', N'QA_MARK Celina', N'Rivera'),
    ('1f1acf7d-0b26-4372-8c75-e5536f88a82a', N'Roles-Cashier-b07343c3', N'QA_MARK Julia', N'Morales'),
    ('19ea0f25-8d86-401c-a407-19f4c2be115d', N'Roles-Groomer-b07343c3', N'QA_MARK Gabriel', N'Torres'),
    ('d70c6ede-c46f-45ab-8bdf-423eef67f076', N'Roles-InventoryStaff-b07343c3', N'QA_MARK Teresa', N'De Leon'),
    ('19c57c6d-ee9e-4535-b1d3-095013b74d2a', N'Roles-Manager-b07343c3', N'QA_MARK Nina', N'Navarro');

BEGIN TRANSACTION;

UPDATE employee
SET FirstName = proposed.FirstName,
    LastName = proposed.LastName,
    ConcurrencyStamp = CONVERT(nvarchar(36), NEWID())
FROM dbo.AspNetUsers AS employee
JOIN @Names AS proposed ON employee.Id = proposed.UserId
WHERE employee.FirstName = N'QA'
  AND employee.LastName = proposed.PreviousLastName
  AND employee.NormalizedEmail LIKE N'QA.%@EXAMPLE.TEST';

DECLARE @Renamed int = @@ROWCOUNT;

COMMIT TRANSACTION;

SELECT @Renamed AS RenamedAccounts,
    COUNT(*) AS AccountsWithExpectedName
FROM dbo.AspNetUsers AS employee
JOIN @Names AS proposed ON employee.Id = proposed.UserId
WHERE employee.FirstName = proposed.FirstName
  AND employee.LastName = proposed.LastName;
