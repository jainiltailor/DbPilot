-- Creates dbpilot_reader, the read-only login DbPilot uses against ShopSample. Safe to run again.
-- It can read query statistics, and nothing else: no table data, and no changes.
-- The password comes from DBPILOT_READER_PASSWORD in .env, through the sqlcmd variable ReaderPassword.

SET NOCOUNT ON;

IF SUSER_ID('dbpilot_reader') IS NULL
    CREATE LOGIN dbpilot_reader WITH PASSWORD = '$(ReaderPassword)', DEFAULT_DATABASE = ShopSample;
ELSE
    ALTER LOGIN dbpilot_reader WITH PASSWORD = '$(ReaderPassword)';

-- Server-wide query statistics, used only when Query Store is off.
GRANT VIEW SERVER PERFORMANCE STATE TO dbpilot_reader;
GO

USE ShopSample;
IF USER_ID('dbpilot_reader') IS NULL
    CREATE USER dbpilot_reader FOR LOGIN dbpilot_reader;

-- Query Store and the other query statistics for this database.
GRANT VIEW DATABASE STATE TO dbpilot_reader;
GO

PRINT 'dbpilot_reader is ready.';
GO
