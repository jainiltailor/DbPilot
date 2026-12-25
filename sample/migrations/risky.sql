-- A migration with one of each risky change DbPilot looks for, and some safe changes it should not flag.

-- Safe: a new table, and an index and a NOT NULL column on it.
CREATE TABLE dbo.Returns (ReturnId int IDENTITY PRIMARY KEY, OrderId int NOT NULL);
CREATE INDEX IX_Returns_OrderId ON dbo.Returns (OrderId);
ALTER TABLE dbo.Returns ADD Reason nvarchar(200) NOT NULL;
GO

-- Safe: NOT NULL with a default, a nullable column, an online index and a filtered update.
ALTER TABLE dbo.Orders ADD IsGift bit NOT NULL CONSTRAINT DF_Orders_IsGift DEFAULT 0;
ALTER TABLE dbo.Orders ADD GiftMessage nvarchar(200) NULL;
CREATE INDEX IX_Orders_ShippingCity ON dbo.Orders (ShippingCity) WITH (ONLINE = ON);
UPDATE dbo.Orders SET Status = 'Cancelled' WHERE Status = 'Abandoned';
GO

-- Risky.
ALTER TABLE dbo.Orders ADD Channel varchar(20) NOT NULL;
ALTER TABLE dbo.Customers DROP COLUMN City;
DROP TABLE dbo.OldInvoices;
EXEC sp_rename N'dbo.Orders.Total', N'OrderTotal', 'COLUMN';
CREATE INDEX IX_Orders_Total ON dbo.Orders (Total);
UPDATE dbo.Orders SET IsGift = 0;
UPDATE dbo.Orders SET Status = 'Pending';
DELETE FROM dbo.OrderLines;
GO

-- Allowed: a risky change that is meant, marked with the rule and a reason.
-- dbpilot-allow: drop-table OldCoupons has been empty and unused since March.
DROP TABLE dbo.OldCoupons;
GO
