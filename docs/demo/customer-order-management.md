# Demo: a customer and order app, step by step

Build a small Customer / Order application with the `asdamir` CLI — on your own machine, offline, without AI. Every command
on this page was run on an empty folder and an empty SQL Server with Tools 2.59.1 (27 December 2026).

## What we build

| Entity | Fields | Related to |
|---|---|---|
| `Customer` | Name, Email, Phone (optional) | has many orders |
| `Product` | Name, Sku, Price, Stock | is on many order items |
| `Order` | CustomerId, OrderDate, Status, Total | one customer, many items |
| `OrderItem` | OrderId, ProductId, Quantity, UnitPrice | one order, one product |

Each gets a table, a REST API, a list page with search, sorting and export, an editor, permissions, a menu entry and tests.

## Before you start

- **.NET 10 SDK** and the CLI: `dotnet tool install -g Asdamir.Tools`
- **SQL Server** on `localhost:1433` — or **Oracle Database 23ai or later** (add `--db oracle` to `new app`; the rest is the same,
  except the SQL of step 3)

## 1. Create the app

```bash
asdamir new app CustomerOrders --mode free
cd CustomerOrders
```

The command asks for the database connection, creates the database, applies the migrations and prints the starter
administrator's password **once**. The app has two tiers: `src/CustomerOrders.Server` (the pages) and
`src/CustomerOrders.Gateway` (the REST API — the only tier that reaches the database).

`--mode free` makes an app that stands alone: its users, roles, menus, texts and settings are tables of its own
database, changed by migrations — it has no pages that manage them. Without `--mode free` the app is managed on
AppManagement's screens — see [below](#the-same-app-managed-from-appmanagement).

## 2. Add the four features

```bash
asdamir new feature Customer  --fields "Name:string,Email:string,Phone:string?"
asdamir new feature Product   --fields "Name:string,Sku:string,Price:decimal,Stock:int"
asdamir new feature Order     --fields "CustomerId:int,OrderDate:datetime,Status:string,Total:decimal"
asdamir new feature OrderItem --fields "OrderId:int,ProductId:int,Quantity:int,UnitPrice:decimal"
```

Run them inside the app folder. One command writes the API, the page, the permissions (`customers.view`,
`customers.manage`), the menu entry, the texts in three languages, three sample rows and the tests — and applies the
migration. Nothing has to be registered by hand. A primary key is an `int`, so a field that points at one is `:int`.

## 3. Relate the tables

The CLI does not know that `CustomerId` means a customer. Say it in a migration of your own,
`src/CustomerOrders.Gateway/db/migrations/V20270101120000__relationships.sql` (the number must sort after the
generated ones):

```sql
-- The generated sample rows carry made-up numbers in the ...Id columns: point them at rows that exist.
UPDATE dbo.Orders     SET CustomerId = (SELECT MIN(Id) FROM dbo.Customers) WHERE CustomerId NOT IN (SELECT Id FROM dbo.Customers);
UPDATE dbo.OrderItems SET OrderId    = (SELECT MIN(Id) FROM dbo.Orders)    WHERE OrderId    NOT IN (SELECT Id FROM dbo.Orders);
UPDATE dbo.OrderItems SET ProductId  = (SELECT MIN(Id) FROM dbo.Products)  WHERE ProductId  NOT IN (SELECT Id FROM dbo.Products);
GO

IF OBJECT_ID(N'dbo.FK_Orders_Customers', N'F') IS NULL
    ALTER TABLE dbo.Orders ADD CONSTRAINT FK_Orders_Customers FOREIGN KEY (CustomerId) REFERENCES dbo.Customers (Id);
IF OBJECT_ID(N'dbo.FK_OrderItems_Orders', N'F') IS NULL
    ALTER TABLE dbo.OrderItems ADD CONSTRAINT FK_OrderItems_Orders FOREIGN KEY (OrderId) REFERENCES dbo.Orders (Id);
IF OBJECT_ID(N'dbo.FK_OrderItems_Products', N'F') IS NULL
    ALTER TABLE dbo.OrderItems ADD CONSTRAINT FK_OrderItems_Products FOREIGN KEY (ProductId) REFERENCES dbo.Products (Id);
IF INDEXPROPERTY(OBJECT_ID(N'dbo.Orders'), N'IX_Orders_CustomerId', 'IndexID') IS NULL
    CREATE INDEX IX_Orders_CustomerId ON dbo.Orders (CustomerId);
IF INDEXPROPERTY(OBJECT_ID(N'dbo.OrderItems'), N'IX_OrderItems_OrderId', 'IndexID') IS NULL
    CREATE INDEX IX_OrderItems_OrderId ON dbo.OrderItems (OrderId);
```

```bash
asdamir db apply --migrations src/CustomerOrders.Gateway/db/migrations
```

## 4. Run it

```bash
./restart-customerorders.sh        # both tiers → https://localhost:7010
```

Sign in with the starter administrator. The first page is **Account security**: an administrator is reminded to set up a
second step (an authenticator app). The four pages are in the menu.

Restart after every new feature: the menu and the texts are read when the app starts.

## 5. Check it

```bash
dotnet build                       # 0 warnings, 0 errors
./run-tests.sh                     # 122 passed; no database needed
asdamir audit lint --path .        # also: audit localization · audit permissions · audit seeds
asdamir app doctor                 # what a newer CLI would generate and this app lacks
```

## What is left to you

- **The words.** The generator knows only English names; translate the Turkish and Russian values in a
  migration of your own that calls `dbo.LocalizationResource_UpsertValue` for the `Page.*`, `Field.*` and `Menu.*` keys
  (the generated `V…__freemode_localize_<plural>.sql` files show the form).
- **Your rules** — a total computed from the items, a customer chosen from a list instead of a number.
- To take a feature back: `asdamir rollback OrderItem`; the whole app: `asdamir rollback app CustomerOrders`.

## The same app, managed from AppManagement

`asdamir new app CustomerOrders` (without `--mode free`) writes an app whose users, roles, menus, texts and settings are kept
in AppManagement. Two things differ:

1. The app is registered once: `new app` writes `db/admin-onboarding/register_customerorders.sql`, applied to AppManagement's database.
2. The menu, permissions and texts of each feature go there too: add `--vault-connection` to `new feature`, or apply
   the files under `db/admin-onboarding`.

The flags, and what each step prints, are in the [CLI guide](../cli.md).

## With Claude Code (optional)

The repository's skills and agents drive the same CLI and add what step 3 leaves to you: the relations, the review and the
checks. Nothing above needs them.

## A phone app for it

`asdamir new mobile` generates a .NET MAUI app that signs in through the same Gateway and keeps the last data for use
without a connection. See [Mobile](../mobile.md).
