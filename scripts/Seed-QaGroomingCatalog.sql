-- Run against the shop database. The sync worker publishes the catalog to the website.
-- Regular PHP prices from Pet Express Philippines listings checked 2026-12-08.
-- https://www.petexpress.com.ph/collections/pet-grooming-supplies
-- https://www.petexpress.com.ph/pages/pet-grooming
-- https://www.petexpress.com.ph/collections/pet-tools?rdir=1
SET NOCOUNT ON;

IF DB_NAME() <> N'PawsNClaws_QA'
    THROW 50001, 'Select the PawsNClaws_QA shop database before running this script.', 1;
IF @@TRANCOUNT <> 0
    THROW 50002, 'Run this script in a new query window with no open transaction.', 1;
SET IMPLICIT_TRANSACTIONS OFF;
SET XACT_ABORT ON;

-- Set this to the email of the authorized QA staff member recording the receipt.
DECLARE @ActorEmail nvarchar(256) = NULL;
DECLARE @DryRun bit = 1; -- Set to 0 to commit after reviewing the dry run.
DECLARE @TestQuantity decimal(18, 3) = 12;
DECLARE @SupplierName nvarchar(150) = N'QA synthetic inventory fixture';
DECLARE @Reference nvarchar(100) = N'QA-GROOMING-CATALOG-20261208';
DECLARE @Now datetime2 = SYSUTCDATETIME();

DECLARE @Inserted TABLE
(
    ProductId uniqueidentifier PRIMARY KEY
);

DECLARE @Catalog TABLE
(
    SKU nvarchar(50) PRIMARY KEY,
    Name nvarchar(200) NOT NULL UNIQUE,
    Price decimal(18, 2) NOT NULL,
    Description nvarchar(500) NOT NULL
);

INSERT @Catalog (SKU, Name, Price, Description)
VALUES
    (N'GROOM-SR-HEAVEN-250', N'Saint Roche Heaven Scent Dog Shampoo 250 mL', 210.00, N'Scented dog shampoo in a 250 mL bottle.'),
    (N'GROOM-SR-HEAVEN-1000', N'Saint Roche Heaven Scent Dog Shampoo 1 L', 550.00, N'Scented dog shampoo in a 1 L bottle.'),
    (N'GROOM-MP-MDC-135', N'Muddy Paws Madre de Cacao Dog Soap 135 g', 229.00, N'Dog bath soap with madre de cacao and virgin coconut oil.'),
    (N'GROOM-PE-WIPES-100', N'Pet Express Pet Wipes 100 Pack', 99.00, N'Pack of 100 wipes for dogs and cats.'),
    (N'GROOM-LD-COMB-STEEL', N'Lucky Dog Double-Sided Steel Pet Comb', 149.00, N'Double-sided steel grooming comb.'),
    (N'GROOM-LD-BRUSH-SLICKER', N'Lucky Dog Steel Slicker Brush', 139.00, N'Steel slicker brush for everyday coat grooming.'),
    (N'GROOM-LD-CLIPPER-ORANGE', N'Lucky Dog Pet Nail Trimmer with File, Orange', 219.00, N'Orange nail trimmer with a separate nail file.');

-- Preserve any existing product and its staff-managed price, visibility, and inventory settings.
BEGIN TRANSACTION;

INSERT dbo.Products
    (Id, SKU, Name, Price, IsActive, CreatedAtUtc, Unit, IsSellable, IsConsumable,
     TracksExpiry, IsVisibleOnline, Category, Description)
OUTPUT inserted.Id INTO @Inserted (ProductId)
SELECT NEWID(), entry.SKU, entry.Name, entry.Price, 1, @Now, N'Each', 1, 0,
    0, 1, N'Grooming', entry.Description
FROM @Catalog AS entry
WHERE NOT EXISTS
    (SELECT 1 FROM dbo.Products WITH (UPDLOCK, HOLDLOCK) WHERE SKU = entry.SKU)
AND NOT EXISTS
    (SELECT 1 FROM dbo.Products WITH (UPDLOCK, HOLDLOCK) WHERE Name = entry.Name);

DECLARE @ProductCount int = @@ROWCOUNT;

IF @ProductCount > 0
BEGIN
    DECLARE @ActorId uniqueidentifier;
    SELECT @ActorId = Id
    FROM dbo.AspNetUsers
    WHERE NormalizedEmail = UPPER(TRIM(@ActorEmail));

    IF @@ROWCOUNT <> 1 OR @ActorId IS NULL
        THROW 50003, 'Set @ActorEmail to a uniquely identified authorized QA staff account.', 1;

    DECLARE @SupplierId uniqueidentifier;
    SELECT @SupplierId = Id
    FROM dbo.InventorySuppliers WITH (UPDLOCK, HOLDLOCK)
    WHERE NormalizedName = UPPER(@SupplierName);

    IF @SupplierId IS NULL
    BEGIN
        SET @SupplierId = NEWID();
        INSERT dbo.InventorySuppliers (Id, Name, NormalizedName)
        VALUES (@SupplierId, @SupplierName, UPPER(@SupplierName));
    END;

    DECLARE @Receipts TABLE
    (
        ProductId uniqueidentifier PRIMARY KEY,
        BatchId uniqueidentifier NOT NULL,
        ReceiptId uniqueidentifier NOT NULL,
        MovementId uniqueidentifier NOT NULL
    );

    INSERT @Receipts (ProductId, BatchId, ReceiptId, MovementId)
    SELECT ProductId, NEWID(), NEWID(), NEWID() FROM @Inserted;

    INSERT dbo.InventoryStocks (Id, ProductId, QuantityOnHand, ReorderLevel, UpdatedAtUtc)
    SELECT NEWID(), ProductId, @TestQuantity, 0, @Now FROM @Receipts;

    INSERT dbo.InventoryBatches (Id, ProductId, Lot, ReceivedAtUtc, OnHand, Quarantined)
    SELECT BatchId, ProductId, @Reference, @Now, @TestQuantity, 0 FROM @Receipts;

    INSERT dbo.StockReceipts
        (Id, ProductId, ActorId, BatchId, SupplierId, Supplier, Reference, Lot,
         Delivered, Accepted, Rejected, ReceivedAtUtc)
    SELECT ReceiptId, ProductId, @ActorId, BatchId, @SupplierId, @SupplierName, @Reference, @Reference,
        @TestQuantity, @TestQuantity, 0, @Now
    FROM @Receipts;

    INSERT dbo.InventoryMovements
        (Id, ProductId, MovementType, QuantityBefore, QuantityChange, QuantityAfter, Reason,
         PerformedByUserId, CreatedAtUtc, OperationId)
    SELECT MovementId, ProductId, N'StockIn', 0, @TestQuantity, @TestQuantity,
        N'QA synthetic inventory fixture', @ActorId, @Now, ReceiptId
    FROM @Receipts;

    INSERT dbo.InventoryMovementAllocations (MovementId, BatchId, QuantityChange)
    SELECT MovementId, BatchId, @TestQuantity FROM @Receipts;

    IF (SELECT COUNT(*)
        FROM @Receipts AS seeded
        JOIN dbo.InventoryStocks AS stock ON stock.ProductId = seeded.ProductId
        JOIN dbo.StockReceipts AS receipt ON receipt.Id = seeded.ReceiptId AND receipt.BatchId = seeded.BatchId
        JOIN dbo.InventoryMovements AS movement ON movement.Id = seeded.MovementId AND movement.OperationId = receipt.Id
        JOIN dbo.InventoryMovementAllocations AS allocation ON allocation.MovementId = movement.Id AND allocation.BatchId = receipt.BatchId
        JOIN dbo.InventoryBatches AS batch ON batch.Id = allocation.BatchId AND batch.ProductId = seeded.ProductId
        WHERE allocation.QuantityChange = @TestQuantity
          AND batch.OnHand - batch.Quarantined = @TestQuantity
          AND stock.QuantityOnHand = @TestQuantity
          AND movement.QuantityAfter = @TestQuantity
          AND receipt.Accepted = @TestQuantity) <> @ProductCount
        THROW 50004, 'The QA inventory receipt and stock balance did not reconcile.', 1;
END;

IF @DryRun = 1
    ROLLBACK TRANSACTION;
ELSE
    COMMIT TRANSACTION;

SELECT @DryRun AS DryRun, @ProductCount AS ProductsProcessed,
    COUNT(*) - @ProductCount AS ExistingProductsSkipped,
    @ProductCount * @TestQuantity AS SyntheticUnitsProcessed
FROM @Catalog;
