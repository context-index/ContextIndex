-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
-- SPDX-FileCopyrightText: 2026 Husam Ebish
-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
-- Shared shop database (SQL Server).
CREATE TABLE sales.Customers (
    Id INT NOT NULL PRIMARY KEY,
    Name NVARCHAR(200) NOT NULL,
    Email NVARCHAR(320) NULL
);
GO

CREATE TABLE sales.Orders (
    Id INT IDENTITY(1,1) NOT NULL,
    CustomerId INT NOT NULL,
    Status NVARCHAR(20) NOT NULL DEFAULT 'New',
    Total DECIMAL(18,2) NOT NULL,
    CONSTRAINT PK_Orders PRIMARY KEY (Id),
    CONSTRAINT FK_Orders_Customers FOREIGN KEY (CustomerId) REFERENCES sales.Customers (Id)
);
GO

CREATE TABLE sales.OrderLines (
    Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
    OrderId INT NOT NULL REFERENCES sales.Orders (Id) ON DELETE CASCADE,
    Sku NVARCHAR(40) NOT NULL,
    Quantity INT NOT NULL
);
GO

CREATE TABLE inventory.Stock (
    Sku NVARCHAR(40) NOT NULL PRIMARY KEY,
    Available INT NOT NULL
);
GO

CREATE INDEX IX_Orders_CustomerId ON sales.Orders (CustomerId);
GO

-- Keeps stock in sync when order lines are written.
CREATE TRIGGER sales.TR_OrderLines_Stock ON sales.OrderLines AFTER INSERT
AS
BEGIN
    UPDATE s SET s.Available = s.Available - i.Quantity
    FROM inventory.Stock s JOIN inserted i ON i.Sku = s.Sku;
END;
GO

CREATE PROCEDURE sales.usp_CloseOrder @OrderId INT
AS
BEGIN
    UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @OrderId;
    SELECT Id, Status FROM sales.Orders WHERE Id = @OrderId;
END;
GO
