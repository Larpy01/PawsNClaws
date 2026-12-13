-- Synthetic internal retail history for the dedicated demonstration database or QA register.
-- sqlcmd -b -S localhost -E -C -d PawsNClaws_Demo2026 -i scripts/Seed-QaRetailHistory2026.sql
--        -v SeedCommit=0 RetailVatRegistered=0 QaRetailActorEmail=qa-cashier@example.test
-- Run first with SeedCommit=0. Use SeedCommit=1 for the reviewed commit. Match RetailVatRegistered to the app.
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET IMPLICIT_TRANSACTIONS OFF;

IF DB_NAME() NOT IN (N'PawsNClaws_Demo2026', N'PawsNClaws_QA_Register')
    THROW 50300, 'Select the dedicated synthetic demo database or isolated QA register.', 1;
IF @@TRANCOUNT <> 0
    THROW 50301, 'Start the seeder from a fresh session without an open transaction.', 1;
IF N'$(SeedCommit)' NOT IN (N'0', N'1') OR N'$(RetailVatRegistered)' NOT IN (N'0', N'1')
    THROW 50302, 'Supply SeedCommit and RetailVatRegistered as 0 or 1.', 1;

DECLARE @Commit bit = CONVERT(bit, N'$(SeedCommit)');
DECLARE @VatRate decimal(5, 4) = CASE WHEN N'$(RetailVatRegistered)' = N'1' THEN 0.12 ELSE 0 END;
DECLARE @ActorEmail nvarchar(256) = UPPER(TRIM(N'$(QaRetailActorEmail)'));
DECLARE @ActorId uniqueidentifier;
DECLARE @FirstDay date = DATEFROMPARTS(2026, 1, 1);
DECLARE @LastDay date = DATEFROMPARTS(2026, 12, 12);
DECLARE @StockedAt datetime2 = DATEADD(hour, -8, CONVERT(datetime2, @FirstDay));
DECLARE @Marker nvarchar(100) = N'QA-RETAIL-HISTORY-2026';
DECLARE @SupplierName nvarchar(150) = N'QA 2026 retail inventory fixture';
DECLARE @Seeded int = 0;

IF @LastDay >= CONVERT(date, DATEADD(hour, 8, SYSUTCDATETIME()))
    THROW 50303, 'Replay this historical fixture after December 12, 2026 in Philippine time.', 1;

DECLARE @Products TABLE
(
    ProductNumber int PRIMARY KEY,
    ProductId uniqueidentifier NOT NULL UNIQUE,
    StockId uniqueidentifier NOT NULL,
    BatchId uniqueidentifier NOT NULL,
    ReceiptId uniqueidentifier NOT NULL,
    ReceiptMovementId uniqueidentifier NOT NULL,
    Sku nvarchar(50) NOT NULL UNIQUE,
    Name nvarchar(200) NOT NULL UNIQUE,
    Category nvarchar(80) NOT NULL,
    Price decimal(18, 2) NOT NULL,
    Remaining decimal(18, 3) NOT NULL,
    OpeningQuantity decimal(18, 3) NULL
);
INSERT @Products
    (ProductNumber, ProductId, StockId, BatchId, ReceiptId, ReceiptMovementId, Sku, Name, Category, Price, Remaining)
SELECT fixture.Number,
       CONVERT(uniqueidentifier, CONCAT('6f642601-07a3-4a7e-9000-', digits.IdSuffix)),
       CONVERT(uniqueidentifier, CONCAT('6f642602-07a3-4a7e-9000-', digits.IdSuffix)),
       CONVERT(uniqueidentifier, CONCAT('6f642603-07a3-4a7e-9000-', digits.IdSuffix)),
       CONVERT(uniqueidentifier, CONCAT('6f642604-07a3-4a7e-9000-', digits.IdSuffix)),
       CONVERT(uniqueidentifier, CONCAT('6f642605-07a3-4a7e-9000-', digits.IdSuffix)),
       CONCAT(N'QA26-', fixture.Sku), CONCAT(N'QA 2026 ', fixture.Name), fixture.Category,
       fixture.Price, 24 + fixture.Number
FROM (VALUES
    (1,  N'DOG-TREATS',   N'Chicken dog treats',     N'Treats',       89.50),
    (2,  N'CAT-KIBBLE',   N'Chicken cat kibble',     N'Food',        219.75),
    (3,  N'DOG-KIBBLE',   N'Adult dog kibble',       N'Food',        339.00),
    (4,  N'CAT-TREAT',    N'Tuna cat treat tubes',   N'Treats',      129.00),
    (5,  N'FEED-BOWL',    N'Steel feeding bowl',    N'Feeding',     179.50),
    (6,  N'SLOW-BOWL',    N'Slow-feeder bowl',      N'Feeding',     259.00),
    (7,  N'ROPE-TOY',     N'Cotton rope tug toy',   N'Toys',         99.75),
    (8,  N'CAT-WAND',     N'Feather cat wand',       N'Toys',        149.00),
    (9,  N'SHAMPOO',      N'Gentle pet shampoo',    N'Grooming',    239.00),
    (10, N'SLICKER',      N'Slicker grooming brush', N'Grooming',   299.50),
    (11, N'WIPES',        N'Unscented pet wipes',    N'Hygiene',     109.00),
    (12, N'LITTER',       N'Bentonite cat litter',   N'Hygiene',     329.75)
) AS fixture(Number, Sku, Name, Category, Price)
CROSS APPLY (VALUES (RIGHT('000000000000' + CONVERT(varchar(12), fixture.Number), 12))) AS digits(IdSuffix);

DECLARE @Sales TABLE
(
    SaleNumber int PRIMARY KEY,
    SaleId uniqueidentifier NOT NULL UNIQUE,
    ShopDate date NOT NULL,
    RecordedAtUtc datetime2 NOT NULL,
    PaymentMethod int NOT NULL,
    OnlineReference varchar(30) NULL,
    Total decimal(18, 2) NULL,
    Tendered decimal(18, 2) NULL
);
WITH Months AS
(
    SELECT monthNumber FROM (VALUES (1),(2),(3),(4),(5),(6),(7),(8),(9),(10),(11),(12)) AS months(monthNumber)
), DailyPatterns AS
(
    SELECT tens.digit * 10 + ones.digit AS OffsetIndex
    FROM (VALUES (0),(1),(2),(3),(4),(5)) AS tens(digit)
    CROSS JOIN (VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) AS ones(digit)
)
INSERT @Sales (SaleNumber, SaleId, ShopDate, RecordedAtUtc, PaymentMethod, OnlineReference)
SELECT numbered.SaleNumber,
       CONVERT(uniqueidentifier, CONCAT('6f642606-07a3-4a7e-9000-', RIGHT('000000000000' + CONVERT(varchar(12), numbered.SaleNumber), 12))),
       days.ShopDate,
       DATEADD(minute, 90 + (patterns.OffsetIndex / period.DayCount) * 38 + (patterns.OffsetIndex * 7 % 30), CONVERT(datetime2, days.ShopDate)),
       method.Value,
       CASE WHEN method.Value = 1 THEN CONCAT('QA26-RETAIL-', RIGHT('000000' + CONVERT(varchar(6), numbered.SaleNumber), 6)) END
FROM Months AS months
CROSS JOIN DailyPatterns AS patterns
CROSS APPLY (VALUES (DATEFROMPARTS(2026, months.monthNumber, 1))) AS startDay(Value)
CROSS APPLY (VALUES (CASE WHEN months.monthNumber = 12 THEN DAY(@LastDay) ELSE DAY(EOMONTH(startDay.Value)) END)) AS period(DayCount)
CROSS APPLY (VALUES (DATEADD(day, patterns.OffsetIndex % period.DayCount, startDay.Value))) AS days(ShopDate)
CROSS APPLY (VALUES ((months.monthNumber - 1) * 60 + patterns.OffsetIndex + 1)) AS numbered(SaleNumber)
CROSS APPLY (VALUES (CASE WHEN ((patterns.OffsetIndex * 11 + months.monthNumber * 7) % 10) < 6 + months.monthNumber % 3 THEN 0 ELSE 1 END)) AS method(Value);

DECLARE @Lines TABLE
(
    SaleNumber int NOT NULL,
    ProductNumber int NOT NULL,
    MovementId uniqueidentifier NOT NULL UNIQUE,
    Quantity int NOT NULL,
    PRIMARY KEY (SaleNumber, ProductNumber)
);
INSERT @Lines (SaleNumber, ProductNumber, MovementId, Quantity)
SELECT sales.SaleNumber,
       (sales.SaleNumber * 7 + MONTH(sales.ShopDate) * 5 + (positions.Number - 1) * 5) % 12 + 1,
       CONVERT(uniqueidentifier, CONCAT('6f642607-07a3-4a7e-9000-', RIGHT('000000000000' + CONVERT(varchar(12), sales.SaleNumber * 10 + positions.Number), 12))),
       1 + (sales.SaleNumber * 3 + positions.Number + MONTH(sales.ShopDate)) % 4
       + CASE WHEN ((sales.SaleNumber % 60) * 13 + positions.Number * 3) % 17 < demand.ExtraUnitsThreshold THEN 1 ELSE 0 END
FROM @Sales AS sales
CROSS JOIN (VALUES (1),(2),(3)) AS positions(Number)
JOIN (VALUES (1,2),(2,1),(3,4),(4,5),(5,3),(6,6),(7,7),(8,4),(9,6),(10,9),(11,12),(12,14))
    AS demand(ShopMonth, ExtraUnitsThreshold) ON demand.ShopMonth = MONTH(sales.ShopDate)
WHERE positions.Number <= 1 + (sales.SaleNumber + MONTH(sales.ShopDate)) % 3;

UPDATE sales
SET Total = basket.Total,
    Tendered = CASE WHEN sales.PaymentMethod = 0 AND sales.SaleNumber % 4 <> 0
                   THEN CEILING(basket.Total / 100.00) * 100.00 ELSE basket.Total END
FROM @Sales AS sales
CROSS APPLY
(
    SELECT SUM(lines.Quantity * products.Price) AS Total
    FROM @Lines AS lines JOIN @Products AS products ON products.ProductNumber = lines.ProductNumber
    WHERE lines.SaleNumber = sales.SaleNumber
) AS basket;

UPDATE products
SET OpeningQuantity = products.Remaining + purchased.Quantity
FROM @Products AS products
CROSS APPLY (SELECT SUM(Quantity) AS Quantity FROM @Lines WHERE ProductNumber = products.ProductNumber) AS purchased;

DECLARE @Shifts TABLE (ShopDate date PRIMARY KEY, ShiftId uniqueidentifier NOT NULL UNIQUE, CashTotal decimal(18, 2) NOT NULL);
INSERT @Shifts (ShopDate, ShiftId, CashTotal)
SELECT ShopDate,
       CONVERT(uniqueidentifier, CONCAT('6f642608-07a3-4a7e-9000-', RIGHT('000000000000' + CONVERT(varchar(12), DATEDIFF(day, @FirstDay, ShopDate) + 1), 12))),
       SUM(Total)
FROM @Sales WHERE PaymentMethod = 0 GROUP BY ShopDate;

BEGIN TRANSACTION;
DECLARE @LockResult int;
EXEC @LockResult = sys.sp_getapplock @Resource = @Marker, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
IF @LockResult < 0 THROW 50304, 'Could not acquire the synthetic retail fixture lock.', 1;

SELECT @ActorId = users.Id
FROM dbo.AspNetUsers AS users
WHERE users.NormalizedEmail = @ActorEmail AND users.IsActive = 1
  AND EXISTS
    (SELECT 1 FROM dbo.AspNetUserRoles AS memberships JOIN dbo.AspNetRoles AS roles ON roles.Id = memberships.RoleId
     WHERE memberships.UserId = users.Id AND roles.NormalizedName IN (N'CASHIER', N'MANAGER', N'ADMIN'));
IF @@ROWCOUNT <> 1 OR @ActorId IS NULL
    THROW 50305, 'Supply a uniquely identified active Cashier, Manager, or Admin in the synthetic database.', 1;

DECLARE @Existing int = (SELECT COUNT(*) FROM @Sales AS planned JOIN dbo.RetailSales AS saved WITH (UPDLOCK, HOLDLOCK) ON saved.Id = planned.SaleId);
IF @Existing = 0
BEGIN
    IF EXISTS (SELECT 1 FROM dbo.Products AS existing WITH (UPDLOCK, HOLDLOCK) JOIN @Products AS planned
              ON existing.Id = planned.ProductId OR existing.SKU = planned.Sku OR existing.Name = planned.Name)
        THROW 50306, 'A synthetic product identifier or name is already in use.', 1;
    IF EXISTS
    (
        SELECT 1 FROM @Shifts AS planned JOIN dbo.CashDrawerShifts AS saved WITH (UPDLOCK, HOLDLOCK)
          ON saved.OpenedAtUtc < DATEADD(hour, 6, CONVERT(datetime2, planned.ShopDate))
         AND (saved.ClosedAtUtc IS NULL OR saved.ClosedAtUtc > DATEADD(hour, 1, CONVERT(datetime2, planned.ShopDate)))
    ) THROW 50311, 'A synthetic historical shift would overlap an existing shift. Select a fresh demonstration database.', 1;

    DECLARE @SupplierId uniqueidentifier;
    SELECT @SupplierId = Id FROM dbo.InventorySuppliers WITH (UPDLOCK, HOLDLOCK) WHERE NormalizedName = UPPER(@SupplierName);
    IF @SupplierId IS NULL
    BEGIN
        SET @SupplierId = '6f642609-07a3-4a7e-9000-000000000001';
        INSERT dbo.InventorySuppliers (Id, Name, NormalizedName) VALUES (@SupplierId, @SupplierName, UPPER(@SupplierName));
    END;

    INSERT dbo.Products
        (Id, SKU, Name, Price, IsActive, CreatedAtUtc, Unit, IsSellable, IsConsumable, TracksExpiry, IsVisibleOnline, Category, Description)
    SELECT ProductId, Sku, Name, Price, 1, @StockedAt, N'Each', 1, 0, 0, 0, Category, N'Synthetic product for the 2026 internal retail demonstration.'
    FROM @Products;

    INSERT dbo.InventoryStocks (Id, ProductId, QuantityOnHand, ReorderLevel, UpdatedAtUtc)
    SELECT StockId, ProductId, Remaining, 8, (SELECT MAX(RecordedAtUtc) FROM @Sales)
    FROM @Products;

    INSERT dbo.InventoryBatches (Id, ProductId, Lot, ReceivedAtUtc, OnHand, Quarantined)
    SELECT BatchId, ProductId, @Marker, @StockedAt, Remaining, 0
    FROM @Products;

    INSERT dbo.StockReceipts
        (Id, ProductId, ActorId, BatchId, SupplierId, Supplier, Reference, Lot, Delivered, Accepted, Rejected, ReceivedAtUtc)
    SELECT ReceiptId, ProductId, @ActorId, BatchId, @SupplierId, @SupplierName, @Marker, @Marker, OpeningQuantity, OpeningQuantity, 0, @StockedAt
    FROM @Products;

    INSERT dbo.InventoryMovements
        (Id, ProductId, MovementType, QuantityBefore, QuantityChange, QuantityAfter, Reason, PerformedByUserId, CreatedAtUtc, OperationId)
    SELECT ReceiptMovementId, ProductId, N'StockIn', 0, OpeningQuantity, OpeningQuantity, @Marker, @ActorId, @StockedAt, ReceiptId
    FROM @Products;

    INSERT dbo.InventoryMovementAllocations (MovementId, BatchId, QuantityChange)
    SELECT ReceiptMovementId, BatchId, OpeningQuantity FROM @Products;

    INSERT dbo.RetailSales
        (Id, RecordedByEmployeeId, RecordedAtUtc, Total, VatRate, VatAmount, Tendered, PaymentMethod, OnlinePaymentReference, ReturnsQuarantined)
    SELECT SaleId, @ActorId, RecordedAtUtc, Total, @VatRate, ROUND(Total * @VatRate / (1 + @VatRate), 2), Tendered, PaymentMethod, OnlineReference, 0
    FROM @Sales;
    SET @Seeded = @@ROWCOUNT;

    WITH RunningStock AS
    (
        SELECT lines.MovementId, products.ProductId, lines.Quantity, sales.RecordedAtUtc, sales.SaleId,
               products.OpeningQuantity - SUM(lines.Quantity) OVER
                   (PARTITION BY lines.ProductNumber ORDER BY sales.RecordedAtUtc, sales.SaleNumber ROWS UNBOUNDED PRECEDING) AS Balance
        FROM @Lines AS lines
        JOIN @Products AS products ON products.ProductNumber = lines.ProductNumber
        JOIN @Sales AS sales ON sales.SaleNumber = lines.SaleNumber
    )
    INSERT dbo.InventoryMovements
        (Id, ProductId, MovementType, QuantityBefore, QuantityChange, QuantityAfter, Reason, PerformedByUserId, CreatedAtUtc, OperationId)
    SELECT MovementId, ProductId, N'Sale', Balance + Quantity, -Quantity, Balance,
           CONCAT(@Marker, N' receipt ', CONVERT(nvarchar(36), SaleId)), @ActorId, RecordedAtUtc, MovementId
    FROM RunningStock;

    INSERT dbo.InventoryMovementAllocations (MovementId, BatchId, QuantityChange)
    SELECT lines.MovementId, products.BatchId, -lines.Quantity
    FROM @Lines AS lines JOIN @Products AS products ON products.ProductNumber = lines.ProductNumber;

    INSERT dbo.RetailSaleLines (SaleId, ProductId, InventoryMovementId, Name, Sku, Quantity, UnitPrice)
    SELECT sales.SaleId, products.ProductId, lines.MovementId, products.Name, products.Sku, lines.Quantity, products.Price
    FROM @Lines AS lines
    JOIN @Sales AS sales ON sales.SaleNumber = lines.SaleNumber
    JOIN @Products AS products ON products.ProductNumber = lines.ProductNumber;

    -- 09:00 to 14:00 Manila time. These are closed historical shifts, never a live open drawer.
    DECLARE @Float decimal(18, 2) = 1500.00;
    INSERT dbo.CashDrawerShifts (Id, OpeningCash, OpenedByEmployeeId, OpenedAtUtc, ClosedByEmployeeId, ClosedAtUtc, CountedCash, ExpectedAtClose)
    SELECT ShiftId, @Float, @ActorId, DATEADD(hour, 1, CONVERT(datetime2, ShopDate)), @ActorId,
           DATEADD(hour, 6, CONVERT(datetime2, ShopDate)), @Float + CashTotal, @Float + CashTotal
    FROM @Shifts;

    INSERT dbo.CashDrawerEntries (Id, ShiftId, ReferenceId, Kind, Amount, RecordedByEmployeeId, RecordedAtUtc, Reason)
    SELECT sales.SaleId, shifts.ShiftId, sales.SaleId, 0, sales.Total, @ActorId, sales.RecordedAtUtc, @Marker
    FROM @Sales AS sales JOIN @Shifts AS shifts ON shifts.ShopDate = sales.ShopDate
    WHERE sales.PaymentMethod = 0;

    IF EXISTS
    (
        SELECT 1 FROM @Products AS planned
        JOIN dbo.InventoryStocks AS stocks ON stocks.Id = planned.StockId
        JOIN dbo.InventoryBatches AS batches ON batches.Id = planned.BatchId
        WHERE stocks.QuantityOnHand <> planned.Remaining OR batches.OnHand <> planned.Remaining
    ) THROW 50307, 'Synthetic stock balances did not reconcile.', 1;
END;

-- Replay checks the original sale snapshots. Later sales and approved refunds can still change live QA stock.
IF @Existing NOT IN (0, 720) OR (SELECT COUNT(*) FROM @Sales) <> 720 OR EXISTS
(
    SELECT SaleId, RecordedAtUtc, Total, Tendered, PaymentMethod, OnlineReference FROM @Sales
    EXCEPT
    SELECT saved.Id, saved.RecordedAtUtc, saved.Total, saved.Tendered, saved.PaymentMethod, saved.OnlinePaymentReference
    FROM dbo.RetailSales AS saved JOIN @Sales AS planned ON planned.SaleId = saved.Id
) THROW 50308, 'Synthetic receipt snapshots are incomplete or were changed. No changes were committed.', 1;

IF (SELECT COUNT(*) FROM dbo.RetailSaleLines AS saved JOIN @Sales AS planned ON planned.SaleId = saved.SaleId) <> (SELECT COUNT(*) FROM @Lines)
   OR EXISTS
   (
       SELECT sales.SaleId, products.ProductId, lines.MovementId, lines.Quantity, products.Price
       FROM @Lines AS lines JOIN @Sales AS sales ON sales.SaleNumber = lines.SaleNumber
       JOIN @Products AS products ON products.ProductNumber = lines.ProductNumber
       EXCEPT
       SELECT saved.SaleId, saved.ProductId, saved.InventoryMovementId, saved.Quantity, saved.UnitPrice
       FROM dbo.RetailSaleLines AS saved JOIN @Sales AS planned ON planned.SaleId = saved.SaleId
   ) THROW 50309, 'Synthetic line totals or product allocations did not reconcile.', 1;

IF EXISTS
(
    SELECT sales.SaleId, sales.Total, shifts.ShiftId
    FROM @Sales AS sales JOIN @Shifts AS shifts ON shifts.ShopDate = sales.ShopDate WHERE sales.PaymentMethod = 0
    EXCEPT
    SELECT entries.ReferenceId, entries.Amount, entries.ShiftId
    FROM dbo.CashDrawerEntries AS entries JOIN @Sales AS sales ON sales.SaleId = entries.ReferenceId
    WHERE entries.Kind = 0
) THROW 50310, 'Synthetic cash drawer entries did not reconcile with the receipts.', 1;

IF EXISTS
(
    SELECT shifts.ShiftId, shifts.CashTotal
    FROM @Shifts AS shifts
    EXCEPT
    SELECT saved.Id, saved.ExpectedAtClose - saved.OpeningCash
    FROM dbo.CashDrawerShifts AS saved JOIN @Shifts AS planned ON planned.ShiftId = saved.Id
) THROW 50312, 'Synthetic cash shift balances did not reconcile.', 1;

IF @Commit = 1 COMMIT TRANSACTION;
ELSE ROLLBACK TRANSACTION;

SELECT DB_NAME() AS DatabaseName, @Commit AS Committed, @Seeded AS NewReceipts, @Existing AS ExistingReceipts,
       (SELECT COUNT(*) FROM @Lines) AS ReceiptLines, (SELECT COUNT(*) FROM @Products) AS SyntheticProducts,
       (SELECT COUNT(*) FROM @Shifts) AS ClosedSyntheticShifts;

SELECT MONTH(ShopDate) AS ShopMonth, COUNT(*) AS Receipts,
       SUM(CASE WHEN PaymentMethod = 0 THEN 1 ELSE 0 END) AS CashReceipts,
       SUM(CASE WHEN PaymentMethod = 1 THEN 1 ELSE 0 END) AS OnlineReceipts, SUM(Total) AS GrossSales
FROM @Sales GROUP BY MONTH(ShopDate) ORDER BY ShopMonth;
