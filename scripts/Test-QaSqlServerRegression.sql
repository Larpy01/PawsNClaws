-- Open a new SSMS query connected to the migrated PawsNClaws_QA database.
-- All fixture rows are rolled back. Run the entire script in one execution.
IF DB_NAME() <> N'PawsNClaws_QA'
    THROW 51000, 'Select PawsNClaws_QA in the SSMS database dropdown and rerun.', 1;
IF @@TRANCOUNT <> 0
    THROW 51000, 'Use a new query window with no open transaction.', 1;
IF OBJECT_ID(N'dbo.StockOutRequests', N'U') IS NULL
   OR COL_LENGTH(N'dbo.InventoryMovements', N'StockOutRequestId') IS NULL
   OR COL_LENGTH(N'dbo.Products', N'IsVisibleOnline') IS NULL
    THROW 51000, 'The QA database needs the Local application migrations.', 1;

SET NOCOUNT ON;
SET IMPLICIT_TRANSACTIONS OFF;
-- Expected constraint errors must leave the transaction usable.
SET XACT_ABORT OFF;
SET ANSI_WARNINGS ON;
SET ANSI_PADDING ON;
SET ANSI_NULLS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;

DECLARE @now datetime2 = SYSUTCDATETIME();
DECLARE @tag nvarchar(36) = CONVERT(nvarchar(36), NEWID());
DECLARE @sku nvarchar(50) = N'QA-' + @tag;
DECLARE @name nvarchar(200) = N'QA Product ' + @tag;
DECLARE @product uniqueidentifier = NEWID(), @otherProduct uniqueidentifier = NEWID();
DECLARE @requester uniqueidentifier = NEWID(), @reviewer uniqueidentifier = NEWID();
DECLARE @request uniqueidentifier = NEWID(), @submission uniqueidentifier = NEWID();
DECLARE @results TABLE (Step int PRIMARY KEY, [Check] nvarchar(100), Result nvarchar(10));

BEGIN TRY
    BEGIN TRANSACTION;

    INSERT dbo.Products (Id, SKU, Name, Price, IsActive, CreatedAtUtc,
                         IsConsumable, IsSellable, IsVisibleOnline, TracksExpiry, Unit)
    VALUES (@product, @sku, @name, 1, 1, @now, 0, 1, 0, 0, N'Each'),
           (@otherProduct, @sku + N'-2', @name + N' 2', 1, 1, @now, 0, 1, 0, 0, N'Each');

    BEGIN TRY
        INSERT dbo.Products (Id, SKU, Name, Price, IsActive, CreatedAtUtc,
                             IsConsumable, IsSellable, IsVisibleOnline, TracksExpiry, Unit)
        VALUES (NEWID(), @sku, @name + N' 3', 1, 1, @now, 0, 1, 0, 0, N'Each');
        THROW 51001, 'Duplicate SKU was accepted.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() NOT IN (2601, 2627) OR ERROR_MESSAGE() NOT LIKE N'%IX[_]Products[_]SKU%'
            THROW;
        INSERT @results VALUES (1, N'Duplicate SKU rejected', N'PASS');
    END CATCH;

    BEGIN TRY
        INSERT dbo.Products (Id, SKU, Name, Price, IsActive, CreatedAtUtc,
                             IsConsumable, IsSellable, IsVisibleOnline, TracksExpiry, Unit)
        VALUES (NEWID(), @sku + N'-3', @name, 1, 1, @now, 0, 1, 0, 0, N'Each');
        THROW 51002, 'Duplicate product name was accepted.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() NOT IN (2601, 2627) OR ERROR_MESSAGE() NOT LIKE N'%UX[_]Products[_]Name%'
            THROW;
        INSERT @results VALUES (2, N'Duplicate product name rejected', N'PASS');
    END CATCH;

    INSERT dbo.AspNetUsers (Id, FirstName, LastName, IsActive, EmailConfirmed,
                            PhoneNumberConfirmed, TwoFactorEnabled, LockoutEnabled, AccessFailedCount)
    VALUES (@requester, N'QA', N'Requester', 1, 0, 0, 0, 0, 0),
           (@reviewer, N'QA', N'Reviewer', 1, 0, 0, 0, 0, 0);

    BEGIN TRY
        INSERT dbo.StockOutRequests (Id, ProductId, Quantity, ReasonCategory, Reason, Status,
                                     SubmittedByUserId, SubmittedAtUtc, SubmissionOperationId,
                                     DecidedByUserId, DecidedAtUtc)
        VALUES (NEWID(), @product, 1, N'Defective', N'QA disposal', N'Approved',
                @requester, @now, NEWID(), @requester, @now);
        THROW 51003, 'Stock Out self-approval was accepted.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() <> 547 OR ERROR_MESSAGE() NOT LIKE N'%CK[_]StockOutRequests[_]Decision%'
            THROW;
        INSERT @results VALUES (3, N'Stock Out self-approval rejected', N'PASS');
    END CATCH;

    INSERT dbo.StockOutRequests (Id, ProductId, Quantity, ReasonCategory, Reason, Status,
                                 SubmittedByUserId, SubmittedAtUtc, SubmissionOperationId,
                                 DecidedByUserId, DecidedAtUtc)
    VALUES (@request, @product, 1, N'Defective', N'QA disposal', N'Approved',
            @requester, @now, @submission, @reviewer, @now);

    BEGIN TRY
        INSERT dbo.StockOutRequests (Id, ProductId, Quantity, ReasonCategory, Reason, Status,
                                     SubmittedByUserId, SubmittedAtUtc, SubmissionOperationId)
        VALUES (NEWID(), @product, 1, N'Defective', N'QA disposal', N'Pending',
                @requester, @now, @submission);
        THROW 51004, 'Duplicate Stock Out submission was accepted.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() NOT IN (2601, 2627)
           OR ERROR_MESSAGE() NOT LIKE N'%UX[_]StockOutRequests[_]SubmissionOperationId%'
            THROW;
        INSERT @results VALUES (4, N'Duplicate Stock Out submission rejected', N'PASS');
    END CATCH;

    BEGIN TRY
        INSERT dbo.InventoryMovements (Id, ProductId, MovementType, StockOutReason, Reason,
                                       QuantityBefore, QuantityChange, QuantityAfter,
                                       PerformedByUserId, CreatedAtUtc, OperationId, StockOutRequestId)
        VALUES (NEWID(), @otherProduct, N'StockOut', N'Defective', N'QA disposal',
                3, -1, 2, @reviewer, @now, NEWID(), @request);
        THROW 51005, 'Stock Out movement for the wrong product was accepted.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() <> 547
           OR ERROR_MESSAGE() NOT LIKE N'%FK[_]InventoryMovements[_]StockOutRequests[_]StockOutRequestId[_]ProductId%'
            THROW;
        INSERT @results VALUES (5, N'Stock Out movement for the wrong product rejected', N'PASS');
    END CATCH;

    INSERT dbo.InventoryMovements (Id, ProductId, MovementType, StockOutReason, Reason,
                                   QuantityBefore, QuantityChange, QuantityAfter,
                                   PerformedByUserId, CreatedAtUtc, OperationId, StockOutRequestId)
    VALUES (NEWID(), @product, N'StockOut', N'Defective', N'QA disposal',
            3, -1, 2, @reviewer, @now, NEWID(), @request);
    INSERT @results VALUES (6, N'Valid Stock Out movement accepted', N'PASS');

    BEGIN TRY
        INSERT dbo.InventoryMovements (Id, ProductId, MovementType, StockOutReason, Reason,
                                       QuantityBefore, QuantityChange, QuantityAfter,
                                       PerformedByUserId, CreatedAtUtc, OperationId, StockOutRequestId)
        VALUES (NEWID(), @product, N'StockOut', N'Defective', N'QA disposal',
                3, -1, 2, @reviewer, @now, NEWID(), @request);
        THROW 51006, 'A second movement for one Stock Out request was accepted.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() NOT IN (2601, 2627)
           OR ERROR_MESSAGE() NOT LIKE N'%UX[_]InventoryMovements[_]StockOutRequestId%'
            THROW;
        INSERT @results VALUES (7, N'Second movement for one Stock Out request rejected', N'PASS');
    END CATCH;

    ROLLBACK TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;

SELECT Step, [Check], Result FROM @results ORDER BY Step;

-- Migration history confirms installation. History preservation needs data from before the upgrade.
SELECT MigrationId, ProductVersion
FROM dbo.__EFMigrationsHistory
WHERE MigrationId IN (N'20261125031706_AddInventoryFoundation',
                      N'20261126053025_AddStockOutApprovalFoundation')
ORDER BY MigrationId;

-- Employee role enforcement runs in the application service. Test it through the
-- internal app as Business Admin or run SqlServerRegressionTests for the full suite.
