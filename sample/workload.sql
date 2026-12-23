-- A day in the shop, in a few seconds: the five slow queries, and the ordinary fast queries around them.
-- Query Store records every run, so dbpilot queries has something to find. Safe to run again: it only reads.

SET NOCOUNT ON;
USE ShopSample;
GO

DECLARE @i int = 0, @n int, @month int, @email nvarchar(200), @rows int;

WHILE @i < 400
BEGIN
    -- Ordinary, fast queries: looking up one order, one product, one customer by their keys.
    SET @n = 1 + (@i * 7919) % 400000;
    SELECT @rows = COUNT(*) FROM dbo.Orders o JOIN dbo.OrderLines l ON l.OrderId = o.OrderId WHERE o.OrderId = @n;
    SELECT @rows = COUNT(*) FROM dbo.Products WHERE ProductId = 1 + @i % 2000;
    SELECT @rows = COUNT(*) FROM dbo.Customers WHERE CustomerId = 1 + (@i * 31) % 50000;

    -- The five slow queries, run less often, as a shop's reports and screens would.
    IF @i % 20 = 0
    BEGIN
        EXEC slow.CustomerOrderHistory @CustomerId = @n;
        SET @month = 1 + @i % 11;
        EXEC slow.OrdersInMonth @Year = 2026, @Month = @month;
        SELECT TOP (1) @email = Email FROM dbo.Customers WHERE CustomerId = 1 + (@i * 13) % 50000;
        EXEC slow.FindCustomerByEmail @Email = @email;
        EXEC slow.OrdersShippedTo @CityPart = N'ing';
    END;

    -- The warehouse screen refreshes its list of pending orders often.
    IF @i % 4 = 0
        EXEC slow.PendingOrders;

    SET @i += 1;
END;
GO

PRINT 'The workload has run.';
GO
