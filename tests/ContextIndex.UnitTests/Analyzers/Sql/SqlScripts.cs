// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.UnitTests.Analyzers.Sql;

/// <summary>Realistic multi-statement scripts. Line numbers asserted by the tests refer to these texts.</summary>
internal static class SqlScripts
{
    /// <summary>SQL Server DDL: bracketed schema-qualified names, inline and table-level keys, ALTER TABLE FK, indexes, trigger, procedure, view.</summary>
    public const string SqlServer = """
        -- Sales schema for the order service.
        SET ANSI_NULLS ON;
        GO

        -- Customers who can place orders.
        CREATE TABLE [sales].[Customers] (
            [CustomerId] INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_Customers] PRIMARY KEY CLUSTERED,
            [Email] NVARCHAR(256) NOT NULL UNIQUE,
            [DisplayName] NVARCHAR(100) NULL,
            [CreatedAt] DATETIME2(3) NOT NULL CONSTRAINT [DF_Customers_CreatedAt] DEFAULT (SYSUTCDATETIME())
        );
        GO

        CREATE TABLE [sales].[Orders] (
            [OrderId] INT IDENTITY(1,1) NOT NULL,
            [CustomerId] INT NOT NULL REFERENCES [sales].[Customers] ([CustomerId]),
            [Status] VARCHAR(20) NOT NULL DEFAULT ('new'),
            [Total] DECIMAL(18, 2) NOT NULL DEFAULT ((0)),
            CONSTRAINT [PK_Orders] PRIMARY KEY CLUSTERED ([OrderId] ASC)
        );
        GO

        CREATE TABLE [sales].[OrderLines] (
            [OrderId] INT NOT NULL,
            [LineNo] INT NOT NULL,
            [ProductId] INT NOT NULL,
            [Quantity] INT NOT NULL,
            [UnitPrice] DECIMAL(18, 2) NOT NULL,
            CONSTRAINT [PK_OrderLines] PRIMARY KEY ([OrderId], [LineNo])
        );
        GO

        ALTER TABLE [sales].[OrderLines] WITH CHECK
            ADD CONSTRAINT [FK_OrderLines_Orders] FOREIGN KEY ([OrderId])
            REFERENCES [sales].[Orders] ([OrderId]) ON DELETE CASCADE;
        GO

        CREATE NONCLUSTERED INDEX [IX_Orders_CustomerId] ON [sales].[Orders] ([CustomerId]) INCLUDE ([Status]);
        GO

        CREATE UNIQUE INDEX [UX_Customers_Email] ON [sales].[Customers] ([Email]);
        GO

        -- Keeps order totals in sync with the order lines.
        CREATE TRIGGER [sales].[trg_OrderLines_Total]
        ON [sales].[OrderLines]
        AFTER INSERT, UPDATE
        AS
        BEGIN
            SET NOCOUNT ON;
            UPDATE o
               SET o.[Total] = x.[Total]
              FROM [sales].[Orders] AS o
              JOIN (SELECT l.[OrderId], SUM(l.[Quantity] * p.[Price]) AS [Total]
                      FROM [sales].[OrderLines] AS l
                      JOIN [catalog].[Products] AS p ON p.[ProductId] = l.[ProductId]
                     GROUP BY l.[OrderId]) AS x ON x.[OrderId] = o.[OrderId]
             WHERE o.[OrderId] IN (SELECT [OrderId] FROM inserted);
        END;
        GO

        CREATE OR ALTER PROCEDURE [sales].[usp_CloseOrder]
            @OrderId INT,
            @Reason NVARCHAR(200) = NULL
        AS
        BEGIN
            SET NOCOUNT ON;
            WITH OpenLines AS (
                SELECT [OrderId], [LineNo] FROM [sales].[OrderLines] WHERE [OrderId] = @OrderId
            )
            SELECT * INTO #Lines FROM OpenLines;

            INSERT INTO [audit].[OrderEvents] ([OrderId], [Event], [Reason])
            SELECT [OrderId], 'closed', @Reason FROM #Lines;

            UPDATE [sales].[Orders] SET [Status] = 'closed' WHERE [OrderId] = @OrderId;

            EXEC [sales].[usp_RecalculateTotals] @OrderId = @OrderId;
            EXEC sp_executesql N'SELECT 1';
        END;
        GO

        CREATE VIEW [sales].[vw_OrderSummary]
        AS
        SELECT o.[OrderId], c.[Email], o.[Total]
          FROM [sales].[Orders] AS o
          INNER JOIN [sales].[Customers] AS c ON c.[CustomerId] = o.[CustomerId]
          LEFT JOIN [sales].[OrderLines] AS l ON l.[OrderId] = o.[OrderId];
        GO
        """;

    /// <summary>PostgreSQL DDL: serial, REFERENCES ... ON DELETE CASCADE, CREATE INDEX IF NOT EXISTS, plpgsql function, trigger, materialized view.</summary>
    public const string PostgreSql = """
        -- PostgreSQL schema for the billing service.
        CREATE TABLE IF NOT EXISTS billing.customers (
            id          serial PRIMARY KEY,
            email       text NOT NULL UNIQUE,
            tags        text[] DEFAULT '{}'::text[],
            created_at  timestamp with time zone NOT NULL DEFAULT now()
        );

        CREATE TABLE billing.invoices (
            id           bigserial,
            customer_id  integer NOT NULL REFERENCES billing.customers (id) ON DELETE CASCADE,
            amount       numeric(12,2) NOT NULL CHECK (amount >= 0),
            status       varchar(20) NOT NULL DEFAULT 'open'::character varying,
            CONSTRAINT invoices_pkey PRIMARY KEY (id)
        );

        CREATE TABLE billing.invoice_items (
            invoice_id bigint NOT NULL,
            position   int NOT NULL,
            sku        text NOT NULL,
            PRIMARY KEY (invoice_id, position),
            CONSTRAINT invoice_items_invoice_fk FOREIGN KEY (invoice_id)
                REFERENCES billing.invoices (id) ON DELETE CASCADE ON UPDATE NO ACTION
        );

        CREATE INDEX IF NOT EXISTS ix_invoices_customer ON billing.invoices USING btree (customer_id);
        CREATE UNIQUE INDEX CONCURRENTLY ux_customers_email ON ONLY billing.customers (lower(email));

        CREATE OR REPLACE FUNCTION billing.fn_invoice_audit() RETURNS trigger
        LANGUAGE plpgsql AS $$
        DECLARE
            v_count integer;
        BEGIN
            SELECT count(*) INTO v_count FROM billing.invoice_items WHERE invoice_id = NEW.id;
            INSERT INTO billing.audit_log (table_name, row_id, item_count)
            VALUES (TG_TABLE_NAME, NEW.id, v_count);
            PERFORM billing.fn_touch(NEW.customer_id);
            RETURN NEW;
        END;
        $$;

        CREATE TRIGGER trg_invoices_audit
            AFTER INSERT OR UPDATE OF status ON billing.invoices
            FOR EACH ROW EXECUTE FUNCTION billing.fn_invoice_audit();

        CREATE MATERIALIZED VIEW billing.customer_totals AS
        WITH totals AS (
            SELECT customer_id, sum(amount) AS total FROM billing.invoices GROUP BY customer_id
        )
        SELECT c.id, c.email, t.total
          FROM billing.customers c
          JOIN totals t ON t.customer_id = c.id;
        """;

    /// <summary>SQLite DDL: AUTOINCREMENT, inline REFERENCES, trigger with BEGIN ... END body, view.</summary>
    public const string Sqlite = """
        -- SQLite schema for the mobile cache.
        CREATE TABLE notes (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            title TEXT NOT NULL,
            body TEXT,
            folder_id INTEGER REFERENCES folders(id) ON DELETE SET NULL,
            updated_at TEXT DEFAULT CURRENT_TIMESTAMP
        );

        CREATE TABLE folders (
            id INTEGER PRIMARY KEY,
            name TEXT NOT NULL UNIQUE
        );

        CREATE INDEX idx_notes_folder ON notes (folder_id);

        CREATE TRIGGER notes_touch AFTER UPDATE ON notes
        FOR EACH ROW
        BEGIN
            UPDATE folders SET name = name WHERE id = NEW.folder_id;
            INSERT INTO note_history (note_id, changed_at) VALUES (NEW.id, CURRENT_TIMESTAMP);
        END;

        CREATE VIEW recent_notes AS
        SELECT n.id, n.title, f.name AS folder
          FROM notes n LEFT JOIN folders f ON f.id = n.folder_id
         ORDER BY n.updated_at DESC;
        """;

    /// <summary>MySQL DDL: backticks, AUTO_INCREMENT, inline KEY/UNIQUE KEY, DELIMITER-delimited procedure.</summary>
    public const string MySql = """
        CREATE TABLE `shop`.`products` (
          `id` INT UNSIGNED NOT NULL AUTO_INCREMENT,
          `sku` VARCHAR(64) NOT NULL COMMENT 'Stock keeping unit',
          `price` DECIMAL(10,2) NOT NULL DEFAULT 0.00,
          `updated_at` TIMESTAMP NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
          PRIMARY KEY (`id`),
          UNIQUE KEY `uk_products_sku` (`sku`),
          KEY `idx_products_price` (`price`)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

        CREATE TABLE `shop`.`stock` (
          `product_id` INT UNSIGNED NOT NULL,
          `quantity` INT NOT NULL DEFAULT 0,
          CONSTRAINT `fk_stock_product` FOREIGN KEY (`product_id`) REFERENCES `shop`.`products` (`id`) ON DELETE CASCADE
        ) ENGINE=InnoDB;

        DELIMITER //
        CREATE PROCEDURE `shop`.`restock`(IN p_id INT, IN p_qty INT)
        BEGIN
          UPDATE `shop`.`stock` SET quantity = quantity + p_qty WHERE product_id = p_id;
          IF ROW_COUNT() = 0 THEN
            INSERT INTO `shop`.`stock` (product_id, quantity) VALUES (p_id, p_qty);
          END IF;
          CALL `shop`.`log_restock`(p_id, p_qty);
        END //
        DELIMITER ;
        """;

    /// <summary>T-SQL script where one batch uses non-T-SQL syntax (forces the generic fallback).</summary>
    public const string MixedTSql = """
        CREATE TABLE dbo.Accounts (Id int NOT NULL PRIMARY KEY, Name nvarchar(50) NOT NULL);
        GO
        CREATE TABLE dbo.Broken (Id int NOT NULL PRIMARY KEY AUTOINCREMENT);
        GO
        CREATE PROCEDURE dbo.usp_Touch @Id int
        AS
        BEGIN
            UPDATE a SET Name = Name FROM dbo.Accounts AS a WHERE a.Id = @Id;
            SELECT * FROM dbo.Ledger;
        END
        GO
        """;
}
