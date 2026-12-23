-- Free-mode billing schema, for ORACLE — the app's OWN plans, billing accounts, subscriptions, invoices,
-- payment methods and webhook journal.
--
-- FREE MODE ONLY, and only for an app generated with --billing. A free-tier app is self-contained: billing is
-- served by the app itself (Asdamir.Payments), over these tables in the app's own schema. Single-tenant:
-- there is no AppId and no TenantId column here.
--
-- The Oracle form of FreeModeBillingSchema.sql — the same tables, columns and keys, written the way the
-- framework writes Oracle: a Guid is RAW(16), a flag NUMBER(1), a time TIMESTAMP(3) kept in UTC; a key that
-- contains text is a unique INDEX over NLSSORT(col, 'NLS_SORT=BINARY_CI') because text compares without
-- regard to case; a name Oracle reserves is quoted ("Number").
--
-- Running it again changes nothing (CREATE TABLE / INDEX IF NOT EXISTS); the three starter plans are put back
-- to their seeded values, as on SQL Server.
SET DEFINE OFF

CREATE TABLE IF NOT EXISTS Plans (
  Id            RAW(16) DEFAULT SYS_GUID() NOT NULL CONSTRAINT PK_Plans PRIMARY KEY,
  Code          NVARCHAR2(50) NOT NULL,              -- 'free' | 'pro' | 'business'
  Name          NVARCHAR2(100) NOT NULL,
  Price         NUMBER(19,4) DEFAULT 0 NOT NULL,
  Currency      CHAR(3) DEFAULT 'TRY' NOT NULL,
  Interval      NVARCHAR2(10) DEFAULT N'month' NOT NULL,   -- month | year
  TrialDays     NUMBER(10) DEFAULT 0 NOT NULL,
  FeaturesJson  NCLOB,                               -- {"maxUsers":5,"features":[...]}
  PaddlePriceId NVARCHAR2(200),                      -- Paddle price id (global Merchant-of-Record)
  IsActive      NUMBER(1) DEFAULT 1 NOT NULL CHECK (IsActive IN (0, 1)),
  SortOrder     NUMBER(10) DEFAULT 0 NOT NULL,
  CreatedAtUtc  TIMESTAMP(3) DEFAULT SYS_EXTRACT_UTC(SYSTIMESTAMP) NOT NULL,
  UpdatedAtUtc  TIMESTAMP(3)
);
CREATE UNIQUE INDEX IF NOT EXISTS UQ_Plans_Code ON Plans (NLSSORT(Code, 'NLS_SORT=BINARY_CI'));

CREATE TABLE IF NOT EXISTS BillingAccounts (
  Id                RAW(16) DEFAULT SYS_GUID() NOT NULL CONSTRAINT PK_BillingAccounts PRIMARY KEY,
  Name              NVARCHAR2(200) NOT NULL,
  Email             NVARCHAR2(256) NOT NULL,         -- billing contact
  OwnerUserId       NUMBER(10),                      -- the account owner
  PaddleCustomerRef NVARCHAR2(200),                  -- Paddle customer id
  IsActive          NUMBER(1) DEFAULT 1 NOT NULL CHECK (IsActive IN (0, 1)),
  CreatedAtUtc      TIMESTAMP(3) DEFAULT SYS_EXTRACT_UTC(SYSTIMESTAMP) NOT NULL,
  UpdatedAtUtc      TIMESTAMP(3),
  CONSTRAINT FK_BillingAccounts_Users FOREIGN KEY (OwnerUserId) REFERENCES Users (Id)
);
CREATE INDEX IF NOT EXISTS IX_BillingAccounts_OwnerUserId ON BillingAccounts (OwnerUserId);

CREATE TABLE IF NOT EXISTS Subscriptions (
  Id                     RAW(16) DEFAULT SYS_GUID() NOT NULL CONSTRAINT PK_Subscriptions PRIMARY KEY,
  BillingAccountId       RAW(16) NOT NULL,
  PlanId                 RAW(16) NOT NULL,
  Status                 NVARCHAR2(20) DEFAULT N'trialing' NOT NULL,
  Provider               NVARCHAR2(20),              -- paddle | crypto (null until first paid conversion)
  ProviderSubscriptionId NVARCHAR2(200),
  CurrentPeriodStartUtc  TIMESTAMP(3),
  CurrentPeriodEndUtc    TIMESTAMP(3),
  TrialEndsAtUtc         TIMESTAMP(3),
  CancelAtPeriodEnd      NUMBER(1) DEFAULT 0 NOT NULL CHECK (CancelAtPeriodEnd IN (0, 1)),
  CanceledAtUtc          TIMESTAMP(3),
  CreatedAtUtc           TIMESTAMP(3) DEFAULT SYS_EXTRACT_UTC(SYSTIMESTAMP) NOT NULL,
  UpdatedAtUtc           TIMESTAMP(3),
  CONSTRAINT FK_Subscriptions_BillingAccounts FOREIGN KEY (BillingAccountId) REFERENCES BillingAccounts (Id),
  CONSTRAINT FK_Subscriptions_Plans           FOREIGN KEY (PlanId)           REFERENCES Plans (Id)
);
-- One live subscription per account: unique over the account, for the rows whose status is a live one.
CREATE UNIQUE INDEX IF NOT EXISTS UX_Subscriptions_ActivePerAccount
  ON Subscriptions (CASE WHEN (Status IN ('trialing', 'active', 'past_due')) THEN BillingAccountId END);

CREATE TABLE IF NOT EXISTS Invoices (
  Id                RAW(16) DEFAULT SYS_GUID() NOT NULL CONSTRAINT PK_Invoices PRIMARY KEY,
  BillingAccountId  RAW(16) NOT NULL,
  SubscriptionId    RAW(16),
  "Number"          NVARCHAR2(40),                   -- human invoice number (assigned on issue)
  Amount            NUMBER(19,4) NOT NULL,
  Currency          CHAR(3) DEFAULT 'TRY' NOT NULL,
  Status            NVARCHAR2(20) DEFAULT N'open' NOT NULL,
  DueAtUtc          TIMESTAMP(3),
  PaidAtUtc         TIMESTAMP(3),
  ProviderInvoiceId NVARCHAR2(200),
  PdfPath           NVARCHAR2(400),
  CreatedAtUtc      TIMESTAMP(3) DEFAULT SYS_EXTRACT_UTC(SYSTIMESTAMP) NOT NULL,
  CONSTRAINT FK_Invoices_BillingAccounts FOREIGN KEY (BillingAccountId) REFERENCES BillingAccounts (Id),
  CONSTRAINT FK_Invoices_Subscriptions   FOREIGN KEY (SubscriptionId)   REFERENCES Subscriptions (Id)
);
CREATE INDEX IF NOT EXISTS IX_Invoices_Account ON Invoices (BillingAccountId, CreatedAtUtc DESC);

CREATE TABLE IF NOT EXISTS PaymentMethods (
  Id                RAW(16) DEFAULT SYS_GUID() NOT NULL CONSTRAINT PK_PaymentMethods PRIMARY KEY,
  BillingAccountId  RAW(16) NOT NULL,
  Provider          NVARCHAR2(20) NOT NULL,          -- paddle | crypto
  ProviderMethodRef NVARCHAR2(200) NOT NULL,         -- card token / payment-method id at the provider
  Brand             NVARCHAR2(30),                   -- visa | mastercard | troy | ...
  Last4             CHAR(4),
  ExpMonth          NUMBER(3),
  ExpYear           NUMBER(5),
  IsDefault         NUMBER(1) DEFAULT 0 NOT NULL CHECK (IsDefault IN (0, 1)),
  CreatedAtUtc      TIMESTAMP(3) DEFAULT SYS_EXTRACT_UTC(SYSTIMESTAMP) NOT NULL,
  CONSTRAINT FK_PaymentMethods_BillingAccounts FOREIGN KEY (BillingAccountId) REFERENCES BillingAccounts (Id)
);
CREATE INDEX IF NOT EXISTS IX_PaymentMethods_Account ON PaymentMethods (BillingAccountId);

CREATE TABLE IF NOT EXISTS BillingWebhookEvents (
  Id              NUMBER(19) GENERATED BY DEFAULT ON NULL AS IDENTITY CONSTRAINT PK_BillingWebhookEvents PRIMARY KEY,
  Provider        NVARCHAR2(20) NOT NULL,            -- paddle | crypto
  ProviderEventId NVARCHAR2(200) NOT NULL,           -- the provider's event id (the key a repeat is recognised by)
  Type            NVARCHAR2(100),
  Payload         NCLOB,
  ReceivedAtUtc   TIMESTAMP(3) DEFAULT SYS_EXTRACT_UTC(SYSTIMESTAMP) NOT NULL,
  ProcessedAtUtc  TIMESTAMP(3)
);
CREATE UNIQUE INDEX IF NOT EXISTS UQ_BillingWebhookEvents_ProviderEvent
  ON BillingWebhookEvents (NLSSORT(Provider, 'NLS_SORT=BINARY_CI'), NLSSORT(ProviderEventId, 'NLS_SORT=BINARY_CI'));

-- The three starter plans. Put back to these values on every run, as on SQL Server.
DECLARE
  PROCEDURE plan(p_code NVARCHAR2, p_name NVARCHAR2, p_price NUMBER, p_trialDays NUMBER, p_features NVARCHAR2, p_sortOrder NUMBER) IS
  BEGIN
    MERGE INTO Plans t
    USING (SELECT p_code AS C FROM dual) s ON (t.Code = s.C)
    WHEN MATCHED THEN
      UPDATE SET t.Name = p_name, t.Price = p_price, t.Currency = 'TRY', t.Interval = N'month', t.TrialDays = p_trialDays,
                 t.FeaturesJson = TO_NCLOB(p_features), t.SortOrder = p_sortOrder, t.IsActive = 1,
                 t.UpdatedAtUtc = SYS_EXTRACT_UTC(SYSTIMESTAMP)
    WHEN NOT MATCHED THEN
      INSERT (Code, Name, Price, Currency, Interval, TrialDays, FeaturesJson, SortOrder)
      VALUES (p_code, p_name, p_price, 'TRY', N'month', p_trialDays, TO_NCLOB(p_features), p_sortOrder);
  END;
BEGIN
  plan(N'free',     N'Free',     0.00,    0,  N'{"maxUsers":2,"features":["core"]}', 10);
  plan(N'pro',      N'Standard', 499.00,  14, N'{"maxUsers":10,"features":["core","export","2fa"]}', 20);
  plan(N'business', N'Plus',     1499.00, 14, N'{"maxUsers":50,"features":["core","export","2fa","webhooks","priority_support"]}', 30);
  DBMS_OUTPUT.PUT_LINE('Free-mode billing schema applied: Plans, BillingAccounts, Subscriptions, Invoices, PaymentMethods, BillingWebhookEvents and the three starter plans.');
END;
/
