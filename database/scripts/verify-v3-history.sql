-- Read-only full-content fingerprints. Compare on a QUIET V3 source and its restored copy.
-- Never print row contents: output is table name, count and SHA-256 only.
SET NOCOUNT ON;
IF (DB_NAME() <> N'MiniErp_Test' AND DB_NAME() NOT LIKE N'MiniErp[_]Test[_]%')
    OR OBJECT_ID(N'assistant.Turns') IS NULL
    THROW 51000, 'Select an isolated MiniErp_Test database at V3 migration 13.', 1;
SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
BEGIN TRANSACTION;
CREATE TABLE #History ([Table] nvarchar(257), [Rows] bigint, Sha256 varchar(64));
DECLARE @schema sysname, @table sysname, @keys nvarchar(max), @name nvarchar(257), @sql nvarchar(max);
DECLARE tables CURSOR LOCAL FAST_FORWARD FOR
    SELECT s.name,t.name FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id
    WHERE s.name IN ('catalog','inventory','orders','finance','audit','assistant')
       OR (s.name='dbo' AND t.name='__EFMigrationsHistory');
OPEN tables;
FETCH NEXT FROM tables INTO @schema,@table;
WHILE @@FETCH_STATUS=0
BEGIN
    SET @name=QUOTENAME(@schema)+'.'+QUOTENAME(@table);
    SELECT @keys=STRING_AGG(CONVERT(nvarchar(max),QUOTENAME(c.name)),',') WITHIN GROUP (ORDER BY ic.key_ordinal)
    FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id
    JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
    WHERE i.object_id=OBJECT_ID(@name) AND i.is_primary_key=1 AND ic.key_ordinal>0;
    IF @keys IS NULL THROW 51001, 'A business table has no deterministic primary key.', 1;
    SET @sql=N'INSERT #History SELECT @name,COUNT_BIG(*),CONVERT(varchar(64),HASHBYTES(''SHA2_256'',
        (SELECT * FROM '+@name+N' ORDER BY '+@keys+N' FOR JSON PATH,INCLUDE_NULL_VALUES)),2) FROM '+@name;
    EXEC sys.sp_executesql @sql,N'@name nvarchar(257)',@name;
    FETCH NEXT FROM tables INTO @schema,@table;
END;
CLOSE tables;
DEALLOCATE tables;
SELECT * FROM #History ORDER BY [Table];
COMMIT;
