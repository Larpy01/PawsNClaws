-- Synthetic demonstration catalog. Publish to the website through the existing QA worker.
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;

IF DB_NAME() NOT IN (N'PawsNClaws_QA', N'PawsNClaws_QA_Register')
    THROW 50001, 'Select the QA shop or isolated QA register database.', 1;
IF @@TRANCOUNT <> 0
    THROW 50002, 'Run this script in a new query window with no open transaction.', 1;
SET IMPLICIT_TRANSACTIONS OFF;
SET XACT_ABORT ON;

-- The QA manager records the synthetic receipt.
DECLARE @ActorEmail nvarchar(256) = N'qa-manager@example.test';
DECLARE @DryRun bit = 1; -- Set to 0 to commit after reviewing the dry run.
DECLARE @TestQuantity decimal(18, 3) = 12;
DECLARE @SupplierName nvarchar(150) = N'QA synthetic inventory fixture';
DECLARE @Reference nvarchar(100) = N'QA-DEMO-CATALOG-20261209';
DECLARE @Now datetime2 = SYSUTCDATETIME();

DECLARE @Inserted TABLE
(
    ProductId uniqueidentifier PRIMARY KEY
);

DECLARE @Catalog TABLE
(
    Id uniqueidentifier PRIMARY KEY,
    SKU nvarchar(50) NOT NULL UNIQUE,
    Name nvarchar(200) NOT NULL UNIQUE,
    Price decimal(18, 2) NOT NULL,
    Category nvarchar(80) NOT NULL,
    Description nvarchar(500) NOT NULL
);

-- Fixed identifiers allow the same locally stored images to work on both QA catalogs.
INSERT @Catalog (Id, SKU, Name, Price, Category, Description)
VALUES
    ('9f620802-41c0-4f36-99b6-9977f6bfe101', N'QA-DEMO-BISCUITS', N'Crunchy Dog Biscuits', 129.00, N'Treats', N'Crunchy bone-shaped biscuits for treat time.'),
    ('9f620802-41c0-4f36-99b6-9977f6bfe102', N'QA-DEMO-CAT-FOOD', N'Everyday Cat Kibble', 189.00, N'Pet food', N'Dry cat food for everyday feeding.'),
    ('9f620802-41c0-4f36-99b6-9977f6bfe103', N'QA-DEMO-FEED-BOWL', N'Dog Feeding Bowl', 199.00, N'Feeding', N'A reusable bowl for serving your dog’s meals.'),
    ('9f620802-41c0-4f36-99b6-9977f6bfe104', N'QA-DEMO-BONE-TOY', N'Blue Bone Dog Toy', 159.00, N'Toys', N'A bone-shaped toy for supervised play.'),
    ('9f620802-41c0-4f36-99b6-9977f6bfe105', N'QA-DEMO-TUG-TOY', N'Braided Dog Tug Toy', 179.00, N'Toys', N'A braided toy for supervised tug-and-fetch games.'),
    ('9f620802-41c0-4f36-99b6-9977f6bfe106', N'QA-DEMO-LINT-ROLLER', N'Pet Hair Lint Roller', 109.00, N'Home care', N'An adhesive roller for removing loose pet hair from fabric.');

-- Preserve any existing product and its staff-managed price, visibility, and inventory settings.
BEGIN TRANSACTION;

IF EXISTS (
    SELECT 1 FROM dbo.Products AS existing WITH (UPDLOCK, HOLDLOCK)
    JOIN @Catalog AS entry ON entry.Id = existing.Id
    WHERE entry.SKU <> existing.SKU
)
    THROW 50005, 'A catalog fixture identifier belongs to another product.', 1;

INSERT dbo.Products
    (Id, SKU, Name, Price, IsActive, CreatedAtUtc, Unit, IsSellable, IsConsumable,
     TracksExpiry, IsVisibleOnline, Category, Description)
OUTPUT inserted.Id INTO @Inserted (ProductId)
SELECT entry.Id, entry.SKU, entry.Name, entry.Price, 1, @Now, N'Each', 1, 0,
    0, 1, entry.Category, entry.Description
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
