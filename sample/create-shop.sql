-- The sample shop database DbPilot is tested against: realistic data, and five queries that are slow
-- on purpose, each for a different reason DbPilot must find and explain. See sample/README.md.
-- compose.yaml runs it only when ShopSample does not exist yet.

SET NOCOUNT ON;
GO

-- This collation makes slow query 4's implicit conversion behave as it does on many real servers.
CREATE DATABASE ShopSample COLLATE SQL_Latin1_General_CP1_CI_AS;
GO

-- Query Store records how each query performs. DbPilot reads it in task 3.
ALTER DATABASE ShopSample SET QUERY_STORE = ON (OPERATION_MODE = READ_WRITE, QUERY_CAPTURE_MODE = ALL);
ALTER DATABASE ShopSample SET RECOVERY SIMPLE;
GO

USE ShopSample;
GO

CREATE TABLE dbo.Customers (
    CustomerId int IDENTITY PRIMARY KEY,
    FirstName nvarchar(50) NOT NULL,
    LastName nvarchar(50) NOT NULL,
    Email varchar(200) NOT NULL,
    City nvarchar(50) NOT NULL,
    CreatedAt datetime2(0) NOT NULL
);
CREATE INDEX IX_Customers_Email ON dbo.Customers (Email);

CREATE TABLE dbo.Products (
    ProductId int IDENTITY PRIMARY KEY,
    Sku varchar(20) NOT NULL UNIQUE,
    Name nvarchar(100) NOT NULL,
    Category nvarchar(50) NOT NULL,
    Price decimal(10, 2) NOT NULL
);

-- No index on CustomerId: slow query 1.
CREATE TABLE dbo.Orders (
    OrderId int IDENTITY PRIMARY KEY,
    CustomerId int NOT NULL REFERENCES dbo.Customers (CustomerId),
    OrderDate datetime2(0) NOT NULL,
    Status varchar(20) NOT NULL,
    DeliveryAddress nvarchar(150) NOT NULL,
    ShippingCity nvarchar(50) NOT NULL,
    Notes nvarchar(400) NULL,
    Total decimal(12, 2) NOT NULL
);
CREATE INDEX IX_Orders_OrderDate ON dbo.Orders (OrderDate);
-- No included columns: slow query 3.
CREATE INDEX IX_Orders_Status ON dbo.Orders (Status);

CREATE TABLE dbo.OrderLines (
    OrderLineId int IDENTITY PRIMARY KEY,
    OrderId int NOT NULL REFERENCES dbo.Orders (OrderId),
    ProductId int NOT NULL REFERENCES dbo.Products (ProductId),
    Quantity int NOT NULL,
    UnitPrice decimal(10, 2) NOT NULL
);
CREATE INDEX IX_OrderLines_OrderId ON dbo.OrderLines (OrderId);
GO

-- Turns a number into a well-mixed, repeatable pseudo-random number, so the data looks random but is
-- the same on every run. CHECKSUM of a number alone is just the number, which makes neat cycles.
CREATE FUNCTION dbo.Mix (@n bigint) RETURNS int WITH SCHEMABINDING AS
BEGIN
    RETURN CHECKSUM(HASHBYTES('MD5', CAST(@n AS varchar(20)))) & 2147483647;
END;
GO

-- Data. A numbers table makes the rows in one statement each, which is fast.
CREATE TABLE #Numbers (N int PRIMARY KEY);
INSERT #Numbers (N)
SELECT TOP (1000000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL))
FROM sys.all_objects a CROSS JOIN sys.all_objects b CROSS JOIN sys.all_objects c;

DECLARE @first TABLE (I int PRIMARY KEY, Name nvarchar(50));
INSERT @first VALUES (0,N'Oliver'),(1,N'Amelia'),(2,N'Harry'),(3,N'Isla'),(4,N'George'),(5,N'Ava'),(6,N'Noah'),(7,N'Mia'),
    (8,N'Arjun'),(9,N'Priya'),(10,N'Jack'),(11,N'Sophie'),(12,N'Mohammed'),(13,N'Grace'),(14,N'Leo'),(15,N'Freya'),
    (16,N'Charlie'),(17,N'Zara'),(18,N'Thomas'),(19,N'Emily');
DECLARE @last TABLE (I int PRIMARY KEY, Name nvarchar(50));
INSERT @last VALUES (0,N'Smith'),(1,N'Jones'),(2,N'Taylor'),(3,N'Brown'),(4,N'Williams'),(5,N'Wilson'),(6,N'Patel'),(7,N'Khan'),
    (8,N'Evans'),(9,N'Thomas'),(10,N'Roberts'),(11,N'Walker'),(12,N'Wright'),(13,N'Shah'),(14,N'Hughes'),(15,N'Green'),
    (16,N'Hall'),(17,N'Lewis'),(18,N'Clarke'),(19,N'Ahmed'),(20,N'Turner'),(21,N'Hill'),(22,N'Moore'),(23,N'Cooper');
DECLARE @city TABLE (I int PRIMARY KEY, Name nvarchar(50));
INSERT @city VALUES (0,N'London'),(1,N'Birmingham'),(2,N'Manchester'),(3,N'Leeds'),(4,N'Nottingham'),(5,N'Bristol'),
    (6,N'Sheffield'),(7,N'Leicester'),(8,N'Liverpool'),(9,N'Newcastle'),(10,N'Derby'),(11,N'Coventry');

-- 50,000 customers, joined over the last three years.
INSERT dbo.Customers (FirstName, LastName, Email, City, CreatedAt)
SELECT f.Name, l.Name,
       LOWER(f.Name + '.' + l.Name) + CAST(n.N AS varchar(10)) + '@example.com',
       c.Name,
       DATEADD(minute, -(dbo.Mix(n.N * 7) % (3 * 365 * 24 * 60)), '2026-12-01')
FROM #Numbers n
JOIN @first f ON f.I = n.N % 20
JOIN @last l ON l.I = (n.N / 20) % 24
JOIN @city c ON c.I = dbo.Mix(n.N * 13) % 12
WHERE n.N <= 50000;

DECLARE @category TABLE (I int PRIMARY KEY, Name nvarchar(50), Item nvarchar(50), BasePrice decimal(10, 2));
INSERT @category VALUES (0,N'Kitchen',N'Mug',8.50),(1,N'Kitchen',N'Teapot',24.00),(2,N'Bedroom',N'Duvet cover',39.00),
    (3,N'Bedroom',N'Pillow',14.00),(4,N'Living room',N'Cushion',18.00),(5,N'Living room',N'Throw',32.00),
    (6,N'Bathroom',N'Towel',12.00),(7,N'Bathroom',N'Bath mat',16.00),(8,N'Dining',N'Plate set',45.00),(9,N'Lighting',N'Lamp',55.00);
DECLARE @colour TABLE (I int PRIMARY KEY, Name nvarchar(20));
INSERT @colour VALUES (0,N'Sage'),(1,N'Charcoal'),(2,N'Ivory'),(3,N'Ochre'),(4,N'Navy'),(5,N'Blush'),(6,N'Slate'),(7,N'Terracotta');

-- 2,000 products.
INSERT dbo.Products (Sku, Name, Category, Price)
SELECT 'HW-' + RIGHT('00000' + CAST(n.N AS varchar(10)), 5),
       co.Name + N' ' + ca.Item + N' ' + CAST(n.N % 25 + 1 AS nvarchar(5)),
       ca.Name,
       ca.BasePrice + (dbo.Mix(n.N * 17) % 2000) / 100.0
FROM #Numbers n
JOIN @category ca ON ca.I = n.N % 10
JOIN @colour co ON co.I = (n.N / 10) % 8
WHERE n.N <= 2000;

DECLARE @street TABLE (I int PRIMARY KEY, Name nvarchar(50));
INSERT @street VALUES (0,N'High Street'),(1,N'Station Road'),(2,N'Church Lane'),(3,N'Victoria Road'),(4,N'Mill Lane'),
    (5,N'Park Avenue'),(6,N'Queens Road'),(7,N'The Green'),(8,N'Manor Way'),(9,N'Kings Road');

-- 400,000 orders over two years, numbered in date order like a real shop. About 0.5% are still Pending.
WITH generated AS (
    SELECT 1 + dbo.Mix(n.N * 31) % 50000 AS CustomerId,
           DATEADD(minute, -(dbo.Mix(n.N * 37) % (2 * 365 * 24 * 60)), '2026-12-01') AS OrderDate,
           dbo.Mix(n.N * 41) % 1000 AS R,
           dbo.Mix(n.N * 43) % 12 AS CityIndex,
           dbo.Mix(n.N * 67) AS AddressMix
    FROM #Numbers n
    WHERE n.N <= 400000
)
INSERT dbo.Orders (CustomerId, OrderDate, Status, DeliveryAddress, ShippingCity, Notes, Total)
SELECT g.CustomerId, g.OrderDate,
       -- Recent orders are the ones still open, as in a real shop.
       CASE WHEN g.OrderDate >= '2026-11-28' AND g.R < 250 THEN 'Pending'
            WHEN g.OrderDate >= '2026-11-10' AND g.R < 600 THEN 'Confirmed'
            WHEN g.R < 40 THEN 'Cancelled'
            ELSE 'Dispatched' END,
       CAST(1 + g.AddressMix % 180 AS nvarchar(5)) + N' ' + st.Name + N', ' + c.Name,
       c.Name,
       CASE WHEN g.R % 10 = 0 THEN N'Please leave the parcel with a neighbour if nobody is in. Ring the bell twice.' END,
       0
FROM generated g
JOIN @city c ON c.I = g.CityIndex
JOIN @street st ON st.I = (g.AddressMix / 180) % 10
ORDER BY g.OrderDate;

-- One to four lines per order: about a million lines.
INSERT dbo.OrderLines (OrderId, ProductId, Quantity, UnitPrice)
SELECT o.OrderId, p.ProductId, 1 + dbo.Mix(o.OrderId * 53 + l.L) % 3, p.Price
FROM dbo.Orders o
CROSS APPLY (SELECT TOP (1 + dbo.Mix(o.OrderId * 47) % 4) N AS L FROM #Numbers ORDER BY N) l
JOIN dbo.Products p ON p.ProductId = 1 + dbo.Mix(o.OrderId * 59 + l.L * 61) % 2000;

UPDATE o SET Total = t.Total
FROM dbo.Orders o
JOIN (SELECT OrderId, SUM(Quantity * UnitPrice) AS Total FROM dbo.OrderLines GROUP BY OrderId) t ON t.OrderId = o.OrderId;

DROP TABLE #Numbers;
DROP FUNCTION dbo.Mix;

-- Fresh statistics, as on a database that has been running for a while.
UPDATE STATISTICS dbo.Customers WITH FULLSCAN;
UPDATE STATISTICS dbo.Products WITH FULLSCAN;
UPDATE STATISTICS dbo.Orders WITH FULLSCAN;
UPDATE STATISTICS dbo.OrderLines WITH FULLSCAN;
GO

-- The five slow queries, as stored procedures the sample workload calls.
CREATE SCHEMA slow;
GO

-- 1. Missing index: no index on Orders.CustomerId, so every call reads all 400,000 orders.
CREATE PROCEDURE slow.CustomerOrderHistory @CustomerId int AS
SELECT OrderId, OrderDate, Status, Total
FROM dbo.Orders
WHERE CustomerId = @CustomerId
ORDER BY OrderDate DESC;
GO

-- 2. Function on a column: YEAR() and MONTH() hide OrderDate from its index, so the whole index is scanned.
CREATE PROCEDURE slow.OrdersInMonth @Year int, @Month int AS
SELECT COUNT(*) AS Orders, SUM(Total) AS Revenue
FROM dbo.Orders
WHERE YEAR(OrderDate) = @Year AND MONTH(OrderDate) = @Month;
GO

-- 3. Key lookup: the Status index finds the rows, then looks up every other column one row at a time.
CREATE PROCEDURE slow.PendingOrders AS
SELECT OrderId, CustomerId, OrderDate, ShippingCity, Total
FROM dbo.Orders
WHERE Status = 'Pending';
GO

-- 4. Implicit conversion: an nvarchar parameter against the varchar Email column turns a seek into a scan.
CREATE PROCEDURE slow.FindCustomerByEmail @Email nvarchar(200) AS
SELECT CustomerId, FirstName, LastName, City
FROM dbo.Customers
WHERE Email = @Email;
GO

-- 5. Scan of a large table: a leading wildcard cannot use an index, so all 400,000 orders are read.
CREATE PROCEDURE slow.OrdersShippedTo @CityPart nvarchar(50) AS
SELECT COUNT(*) AS Orders
FROM dbo.Orders
WHERE ShippingCity LIKE N'%' + @CityPart + N'%';
GO

-- Forget the loading statements above, so Query Store holds only the shop's own queries.
ALTER DATABASE ShopSample SET QUERY_STORE CLEAR;

PRINT 'ShopSample is ready.';
GO
