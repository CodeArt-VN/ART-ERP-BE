-- CA.OSM.Execution: partition management for delivery retention.

IF NOT EXISTS (SELECT 1 FROM sys.partition_functions WHERE name = N'PF_OSM_ExecDelivery_Month')
BEGIN
    DECLARE @start DATETIME2(3) = DATEADD(MONTH, DATEDIFF(MONTH, 0, SYSUTCDATETIME()) - 3, 0);
    DECLARE @bounds NVARCHAR(MAX);
    WITH n AS (SELECT TOP (40) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS i FROM sys.all_objects)
    SELECT @bounds = STRING_AGG(CONVERT(NVARCHAR(MAX), N'''' + CONVERT(NVARCHAR(30), DATEADD(MONTH, i, @start), 126) + N''''), N',')
    FROM n;
    EXEC (N'CREATE PARTITION FUNCTION PF_OSM_ExecDelivery_Month (DATETIME2(3)) AS RANGE RIGHT FOR VALUES (' + @bounds + N')');
END;

IF NOT EXISTS (SELECT 1 FROM sys.partition_schemes WHERE name = N'PS_OSM_ExecDelivery_Month')
    CREATE PARTITION SCHEME PS_OSM_ExecDelivery_Month AS PARTITION PF_OSM_ExecDelivery_Month ALL TO ([PRIMARY]);

-- Ensure future partitions exist.
DECLARE @fn INT = (SELECT function_id FROM sys.partition_functions WHERE name = N'PF_OSM_ExecDelivery_Month');
DECLARE @horizon DATETIME2(3) = DATEADD(MONTH, DATEDIFF(MONTH, 0, SYSUTCDATETIME()) + 6, 0);
DECLARE @last DATETIME2(3) = (SELECT MAX(CAST(value AS DATETIME2(3))) FROM sys.partition_range_values WHERE function_id = @fn);
WHILE @last < @horizon
BEGIN
    SET @last = DATEADD(MONTH, 1, @last);
    ALTER PARTITION SCHEME PS_OSM_ExecDelivery_Month NEXT USED [PRIMARY];
    ALTER PARTITION FUNCTION PF_OSM_ExecDelivery_Month() SPLIT RANGE (@last);
END;
