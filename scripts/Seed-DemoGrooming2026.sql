-- SQLCMD: -v SeedCommit=0 previews changes, and SeedCommit=1 commits them.
-- Staff are synthetic reporting actors with no sign-in password.
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME() <> N'PawsNClaws_Demo2026'
    THROW 51000, 'Select PawsNClaws_Demo2026.', 1;
IF @@TRANCOUNT <> 0 OR N'$(SeedCommit)' NOT IN (N'0', N'1')
    THROW 51001, 'Use a new session and specify SeedCommit=0 or 1.', 1;

BEGIN TRANSACTION;
DECLARE @Staff TABLE (Id uniqueidentifier PRIMARY KEY, FirstName nvarchar(100), LastName nvarchar(100), Email nvarchar(256), RoleName nvarchar(256));
INSERT @Staff VALUES
    ('f4532026-0000-4000-8000-000000000001', N'Marco', N'Reyes', N'marco.reyes@example.test', N'Cashier'),
    ('f4532026-0000-4000-8000-000000000002', N'Isabel', N'Santos', N'isabel.santos@example.test', N'Manager'),
    ('f4532026-0000-4000-8000-000000000003', N'Maya', N'Cruz', N'maya.cruz@example.test', N'Groomer');
IF EXISTS (
    SELECT 1 FROM @Staff fixture JOIN dbo.AspNetUsers existing WITH (UPDLOCK, HOLDLOCK)
        ON existing.Id = fixture.Id OR existing.NormalizedEmail = UPPER(fixture.Email)
    WHERE existing.Id <> fixture.Id OR ISNULL(existing.NormalizedEmail, N'') <> UPPER(fixture.Email)
)
    THROW 51002, 'A demo staff fixture conflicts with an existing identity.', 1;

INSERT dbo.AspNetRoles (Id, Name, NormalizedName, ConcurrencyStamp)
SELECT NEWID(), staff.RoleName, UPPER(staff.RoleName), CONVERT(nvarchar(36), NEWID())
FROM @Staff staff
WHERE NOT EXISTS (SELECT 1 FROM dbo.AspNetRoles existing WITH (UPDLOCK, HOLDLOCK) WHERE existing.NormalizedName = UPPER(staff.RoleName));
INSERT dbo.AspNetUsers
    (Id, FirstName, LastName, IsActive, UserName, NormalizedUserName, Email, NormalizedEmail,
     EmailConfirmed, SecurityStamp, ConcurrencyStamp, PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
SELECT Id, FirstName, LastName, 1, Email, UPPER(Email), Email, UPPER(Email), 1,
    CONVERT(nvarchar(36), NEWID()), CONVERT(nvarchar(36), NEWID()), 0, 0, 1, 0
FROM @Staff staff WHERE NOT EXISTS (SELECT 1 FROM dbo.AspNetUsers WHERE Id = staff.Id);
INSERT dbo.AspNetUserRoles (UserId, RoleId)
SELECT staff.Id, role.Id FROM @Staff staff
JOIN dbo.AspNetRoles role ON role.NormalizedName = UPPER(staff.RoleName)
WHERE NOT EXISTS (SELECT 1 FROM dbo.AspNetUserRoles existing WHERE existing.UserId = staff.Id AND existing.RoleId = role.Id);

DECLARE @Manager uniqueidentifier = 'f4532026-0000-4000-8000-000000000002';
DECLARE @Groomer uniqueidentifier = 'f4532026-0000-4000-8000-000000000003';
DECLARE @EffectiveAt datetime2 = '2025-12-31T16:00:00';
DECLARE @Service TABLE (Number int PRIMARY KEY, Id uniqueidentifier UNIQUE, Name nvarchar(120), Price decimal(18,2), Minutes int);
INSERT @Service VALUES
    (1,'f4532026-0000-4000-8100-000000000001',N'Bath and Dry',350,45),
    (2,'f4532026-0000-4000-8100-000000000002',N'Full Groom',650,75),
    (3,'f4532026-0000-4000-8100-000000000003',N'Nail and Paw Care',180,30);
INSERT dbo.GroomingServices (Id, Version, Name, DurationMinutes, IsActive)
SELECT Id, NEWID(), Name, Minutes, 1 FROM @Service s
WHERE NOT EXISTS (SELECT 1 FROM dbo.GroomingServices WITH (UPDLOCK, HOLDLOCK) WHERE Id=s.Id);
INSERT dbo.GroomingPriceRules (Id, Version, ServiceId, Amount, IsActive)
SELECT s.Id, NEWID(), s.Id, s.Price, 1 FROM @Service s
WHERE NOT EXISTS (SELECT 1 FROM dbo.GroomingPriceRules WHERE Id=s.Id);

DECLARE @Consumables TABLE (Number int PRIMARY KEY, Id uniqueidentifier UNIQUE, SKU nvarchar(50), Name nvarchar(200), Unit nvarchar(20),
    Quantity decimal(18,3), Reorder decimal(18,3), UnitCost decimal(18,2));
INSERT @Consumables VALUES
    (1,'f4532026-0000-4000-8200-000000000001',N'DEMO-GR-SHAMPOO',N'Gentle Grooming Shampoo',N'mL',12000,2000,0.58),
    (2,'f4532026-0000-4000-8200-000000000002',N'DEMO-GR-CONDITIONER',N'Coat Conditioner',N'mL',8500,1500,0.72),
    (3,'f4532026-0000-4000-8200-000000000003',N'DEMO-GR-EAR',N'Pet Ear Cleansing Solution',N'mL',4500,800,0.80),
    (4,'f4532026-0000-4000-8200-000000000004',N'DEMO-GR-WIPES',N'Fragrance-Free Pet Wipes',N'Each',1200,180,2.30),
    (5,'f4532026-0000-4000-8200-000000000005',N'DEMO-GR-GAUZE',N'Cotton Gauze Pads',N'Each',600,100,1.50),
    (6,'f4532026-0000-4000-8200-000000000006',N'DEMO-GR-PAWBALM',N'Paw Balm',N'g',1750,300,1.20);
IF EXISTS (
    SELECT 1 FROM dbo.Products p WITH (UPDLOCK, HOLDLOCK) JOIN @Consumables fixture ON p.Id=fixture.Id OR p.SKU=fixture.SKU
    WHERE p.Id<>fixture.Id OR p.SKU<>fixture.SKU
) THROW 51003, 'A grooming consumable fixture conflicts with an existing product.', 1;
DECLARE @NewProducts TABLE (Id uniqueidentifier PRIMARY KEY);
INSERT dbo.Products (Id, SKU, Name, Price, UnitCost, IsActive, CreatedAtUtc, Unit, IsSellable, IsConsumable, TracksExpiry, IsVisibleOnline, Category)
OUTPUT inserted.Id INTO @NewProducts
SELECT Id, SKU, Name, 0, UnitCost, 1, @EffectiveAt, Unit, 0, 1, 0, 0, N'Grooming supplies'
FROM @Consumables c WHERE NOT EXISTS(SELECT 1 FROM dbo.Products WHERE Id=c.Id);
DECLARE @Supplier uniqueidentifier = 'f4532026-0000-4000-8300-000000000001';
DECLARE @SupplierName nvarchar(150) = N'Harbor Pet Supply (Demo)';
IF NOT EXISTS(SELECT 1 FROM dbo.InventorySuppliers WHERE Id=@Supplier)
    INSERT dbo.InventorySuppliers VALUES(@Supplier,@SupplierName,UPPER(@SupplierName));
DECLARE @Lot nvarchar(100) = N'DEMO-GROOM-OPENING';
INSERT dbo.InventoryStocks (Id, ProductId, QuantityOnHand, ReorderLevel, UpdatedAtUtc)
SELECT NEWID(), c.Id, c.Quantity, c.Reorder, @EffectiveAt FROM @Consumables c JOIN @NewProducts n ON n.Id=c.Id;
INSERT dbo.InventoryBatches (Id, ProductId, Lot, ReceivedAtUtc, OnHand, Quarantined)
SELECT c.Id, c.Id, @Lot, @EffectiveAt, c.Quantity, 0 FROM @Consumables c JOIN @NewProducts n ON n.Id=c.Id;
INSERT dbo.StockReceipts (Id, ProductId, ActorId, BatchId, SupplierId, Supplier, Reference, Lot, Delivered, Accepted, Rejected, UnitCost, ReceivedAtUtc)
SELECT c.Id, c.Id, @Manager, c.Id, @Supplier, @SupplierName, @Lot, @Lot, c.Quantity, c.Quantity, 0, c.UnitCost, @EffectiveAt
FROM @Consumables c JOIN @NewProducts n ON n.Id=c.Id;
INSERT dbo.InventoryMovements (Id, ProductId, MovementType, QuantityBefore, QuantityChange, QuantityAfter, Reason, PerformedByUserId, CreatedAtUtc, OperationId)
SELECT c.Id, c.Id, N'StockIn', 0, c.Quantity, c.Quantity, N'Demo opening stock', @Manager, @EffectiveAt, c.Id
FROM @Consumables c JOIN @NewProducts n ON n.Id=c.Id;
INSERT dbo.InventoryMovementAllocations (MovementId, BatchId, QuantityChange)
SELECT c.Id, c.Id, c.Quantity FROM @Consumables c JOIN @NewProducts n ON n.Id=c.Id;
INSERT dbo.GroomingRecipes (Id, Version, ServiceId, ProductId, Unit, Quantity, IsActive)
SELECT NEWID(), NEWID(), s.Id, c.Id, c.Unit, pairs.Quantity, 1
FROM (VALUES (1,1,25.0),(1,2,15.0),(2,1,35.0),(2,2,20.0),(2,3,8.0),(3,4,2.0),(3,5,1.0),(3,6,3.0)) pairs(ServiceNumber, ProductNumber, Quantity)
JOIN @Service s ON s.Number=pairs.ServiceNumber
JOIN @Consumables c ON c.Number=pairs.ProductNumber
WHERE NOT EXISTS(SELECT 1 FROM dbo.GroomingRecipes r WHERE r.ServiceId=s.Id AND r.ProductId=c.Id);

DECLARE @FirstNames TABLE (N int PRIMARY KEY, Name nvarchar(40));
INSERT @FirstNames VALUES (1,N'Ana'),(2,N'Ben'),(3,N'Clara'),(4,N'Diego'),(5,N'Elena'),(6,N'Felix'),(7,N'Grace'),(8,N'Hugo'),(9,N'Inez'),(10,N'Jonah'),(11,N'Kara'),(12,N'Luis');
DECLARE @LastNames TABLE (N int PRIMARY KEY, Name nvarchar(40));
INSERT @LastNames VALUES (1,N'Garcia'),(2,N'Lim'),(3,N'Navarro'),(4,N'Flores'),(5,N'Torres');
DECLARE @PetNames TABLE (N int PRIMARY KEY, Name nvarchar(40));
INSERT @PetNames VALUES
    (1,N'Mochi'),(2,N'Milo'),(3,N'Luna'),(4,N'Coco'),(5,N'Pepper'),(6,N'Biscuit'),(7,N'Bean'),(8,N'Peaches'),(9,N'Tofu'),(10,N'Ollie'),(11,N'Chico'),(12,N'Nala'),
    (13,N'Poppy'),(14,N'Scout'),(15,N'Hazel'),(16,N'Maple'),(17,N'Boba'),(18,N'Kiwi'),(19,N'Ash'),(20,N'Miso'),(21,N'Teddy'),(22,N'Pip'),(23,N'Chai'),(24,N'Daisy'),
    (25,N'Ruby'),(26,N'Suki'),(27,N'Olive'),(28,N'Basil'),(29,N'Atlas'),(30,N'Ringo'),(31,N'Finn'),(32,N'Clover'),(33,N'Juno'),(34,N'Aspen'),(35,N'Cleo'),(36,N'Rusty'),
    (37,N'Nori'),(38,N'Sunny'),(39,N'Mango'),(40,N'Simba'),(41,N'Jasper'),(42,N'Kiko'),(43,N'Lotus'),(44,N'Ziggy'),(45,N'Willow'),(46,N'Meeko'),(47,N'Sesame'),(48,N'Pesto'),
    (49,N'Riley'),(50,N'Harper'),(51,N'Cloud'),(52,N'Ginger'),(53,N'Panda'),(54,N'Smokey'),(55,N'Dexter'),(56,N'Truffle'),(57,N'Mabel'),(58,N'Oreo'),(59,N'Pluto'),(60,N'Lyra');

DECLARE @Appointments TABLE (N int PRIMARY KEY, Id uniqueidentifier UNIQUE, FirstName nvarchar(40), LastName nvarchar(40),
    Pet nvarchar(40), Species nvarchar(20), Breed nvarchar(40), Size nvarchar(20), Sex nvarchar(20), StartsAt datetime2,
    EndsAt datetime2, IsCancelled bit, HasVisit bit, Snapshot nvarchar(max));
INSERT @Appointments
SELECT pet.N, CONVERT(uniqueidentifier, CONCAT(N'f4532026-0000-4000-8400-', RIGHT(CONCAT(N'000000000000', pet.N),12))),
    f.Name, l.Name, pet.Name, profile.Species, profile.Breed, profile.Size,
    IIF(pet.N%2=0,N'Female',N'Male'), moment.StartsAt, DATEADD(minute,service.Minutes,moment.StartsAt),
    IIF(pet.N%9=0,1,0), IIF(pet.N%9<>0 AND pet.N%8<>0,1,0),
    (SELECT CONCAT(f.Name,N' ',l.Name) AS Owner,pet.Name AS Pet,profile.Species,profile.Breed,profile.Size,
        JSON_QUERY((SELECT service.Id AS TargetId,service.Name,JSON_QUERY(N'[]') AS Services,service.Price AS Amount FOR JSON PATH)) AS Lines,
        JSON_QUERY((SELECT c.Id AS ProductId,c.Name,r.Quantity,r.Unit FROM dbo.GroomingRecipes r
            JOIN @Consumables c ON c.Id=r.ProductId WHERE r.ServiceId=service.Id ORDER BY c.Number FOR JSON PATH)) AS Supplies,
        service.Price AS BaseTotal, service.Price AS Total FOR JSON PATH, WITHOUT_ARRAY_WRAPPER)
FROM @PetNames pet JOIN @FirstNames f ON f.N=(pet.N-1)%12+1 JOIN @LastNames l ON l.N=(pet.N-1)/12+1
JOIN @Service service ON service.Number=(pet.N+((pet.N-1)/5))%3+1
CROSS APPLY (SELECT IIF(pet.N%4=0,N'Cat',N'Dog'), IIF(pet.N%4=0,N'Domestic Shorthair',IIF(pet.N%3=0,N'Shih Tzu',N'Mixed Breed')),
    IIF(pet.N%3=0,N'Small',N'Medium')) profile(Species,Breed,Size)
-- UTC+08:00. Dates are within Jan 2 through Dec 10, 2026 Manila time.
CROSS APPLY (SELECT DATETIME2FROMPARTS(2026,(pet.N-1)/5+1,((pet.N-1)%5+1)*2,7+(pet.N%2),0,0,0,0)) moment(StartsAt);

INSERT dbo.CustomerRecords (Id,Version,FirstName,LastName,Email,RecordConsent)
SELECT Id,NEWID(),FirstName,LastName,CONCAT(LOWER(FirstName),N'.',LOWER(LastName),N'@example.test'),1
FROM @Appointments a WHERE NOT EXISTS(SELECT 1 FROM dbo.CustomerRecords existing WITH (UPDLOCK,HOLDLOCK) WHERE existing.Id=a.Id);
INSERT dbo.PetRecords (Id,Version,CustomerId,Name,Species,Breed,Sex,Size)
SELECT Id,NEWID(),Id,Pet,Species,Breed,Sex,Size
FROM @Appointments a WHERE NOT EXISTS(SELECT 1 FROM dbo.PetRecords WHERE Id=a.Id);
INSERT dbo.GroomingQuotes (Id,PetId,LatestRevision)
SELECT Id,Id,1 FROM @Appointments a WHERE NOT EXISTS(SELECT 1 FROM dbo.GroomingQuotes WHERE Id=a.Id);
INSERT dbo.GroomingQuoteRevisions (QuoteId,Number,EmployeeId,CreatedAtUtc,Snapshot)
SELECT Id,1,@Manager,DATEADD(day,-1,StartsAt),Snapshot
FROM @Appointments a WHERE NOT EXISTS(SELECT 1 FROM dbo.GroomingQuoteRevisions WHERE QuoteId=a.Id AND Number=1);
INSERT dbo.GroomingAppointments (Id,Revision,PetId,GroomerId,EstimateId,EstimateVersion,StartsAtUtc,EndsAtUtc,ScheduledBy,ScheduledAtUtc,CancelledAtUtc,CancelledBy,CancellationReason)
SELECT Id,NEWID(),Id,@Groomer,Id,1,StartsAt,EndsAt,@Manager,DATEADD(day,-1,StartsAt),
    CASE WHEN IsCancelled=1 THEN DATEADD(hour,-3,StartsAt) END,
    CASE WHEN IsCancelled=1 THEN @Manager END, CASE WHEN IsCancelled=1 THEN N'Customer rescheduled' END
FROM @Appointments a WHERE NOT EXISTS(SELECT 1 FROM dbo.GroomingAppointments WHERE Id=a.Id);
INSERT dbo.GroomingVisits (Id,EstimateId,EstimateVersion,StartedByEmployeeId,StartedAtUtc,EstimateSnapshot,RevisionToken,PickedUpAtUtc,CollectedBy,PickupRecordedByEmployeeId)
SELECT Id,Id,1,@Groomer,StartsAt,Snapshot,NEWID(),DATEADD(minute,20,EndsAt),CONCAT(FirstName,N' ',LastName),@Groomer
FROM @Appointments a WHERE HasVisit=1 AND NOT EXISTS(SELECT 1 FROM dbo.GroomingVisits WHERE Id=a.Id);

IF (SELECT COUNT(*) FROM dbo.GroomingAppointments a JOIN @Appointments expected ON expected.Id=a.Id
    JOIN dbo.PetRecords pet ON pet.Id=a.PetId AND pet.CustomerId=expected.Id AND pet.Name=expected.Pet
    JOIN dbo.CustomerRecords customer ON customer.Id=pet.CustomerId AND customer.FirstName=expected.FirstName AND customer.LastName=expected.LastName) <> 60
    THROW 51004, 'Grooming appointment fixture relationships did not reconcile.', 1;

SELECT COUNT(*) AS GroomingAppointments, SUM(CONVERT(int,HasVisit)) AS CompletedVisits,
    SUM(CONVERT(int,IsCancelled)) AS Cancellations, COUNT(DISTINCT DATEPART(month,StartsAt)) AS CoveredMonths
FROM @Appointments;
SELECT COUNT(*) AS GroomingConsumables, (SELECT COUNT(*) FROM @NewProducts) AS ConsumablesAdded FROM @Consumables;
IF N'$(SeedCommit)'=N'1' COMMIT TRANSACTION; ELSE ROLLBACK TRANSACTION;

