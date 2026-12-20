-- Free-mode billing stored procedures, for ORACLE — what the app's local billing store (Asdamir.Payments)
-- calls, over the tables of FreeModeBillingSchemaOracle.sql.
--
-- The Oracle form of FreeModeBillingProcs.sql. Each procedure is written to be called by the SAME C# store
-- that calls the SQL Server one (Asdamir.Data.Oracle): dbo.X is X, a parameter @name is p_name, each result
-- set is one OUT SYS_REFCURSOR with the same columns, and "rows affected" is a one-row cursor. A procedure
-- never commits: it runs in the caller's transaction.
--
-- Not here, as on SQL Server: the operator's cross-app lists (free mode has no operator console).
-- Running it again changes nothing (CREATE OR REPLACE).
SET DEFINE OFF

-- ---------------------------------------------------------------------------------------------------
-- Plans
-- ---------------------------------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE Plan_List (p_result OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR
    SELECT Id, Code, Name, Price, Currency, Interval, TrialDays, FeaturesJson, PaddlePriceId, IsActive, SortOrder
      FROM Plans
     WHERE IsActive = 1
     ORDER BY SortOrder, Price;
END;
/

CREATE OR REPLACE PROCEDURE Plan_GetByCode (
  p_code   IN NVARCHAR2,
  p_result OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR
    SELECT Id, Code, Name, Price, Currency, Interval, TrialDays, FeaturesJson, PaddlePriceId, IsActive, SortOrder
      FROM Plans
     WHERE Code = p_code
     FETCH FIRST 1 ROW ONLY;
END;
/

-- ---------------------------------------------------------------------------------------------------
-- Billing accounts
-- ---------------------------------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE BillingAccount_Create (
  p_name        IN NVARCHAR2,
  p_email       IN NVARCHAR2,
  p_ownerUserId IN NUMBER DEFAULT NULL,
  p_result      OUT SYS_REFCURSOR) AS
  v_id RAW(16) := SYS_GUID();
BEGIN
  INSERT INTO BillingAccounts (Id, Name, Email, OwnerUserId) VALUES (v_id, p_name, p_email, p_ownerUserId);
  OPEN p_result FOR SELECT CAST(v_id AS RAW(16)) AS Id FROM dual;
END;
/

-- The whole shape the shared account row has: TenantId and AppId belong to the control plane's tables and are
-- not columns here, so they are answered as NULL.
CREATE OR REPLACE PROCEDURE BillingAccount_GetByOwner (
  p_ownerUserId IN NUMBER,
  p_result      OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR
    SELECT Id, Name, Email, OwnerUserId, CAST(NULL AS RAW(16)) AS TenantId, PaddleCustomerRef, IsActive,
           CAST(NULL AS RAW(16)) AS AppId
      FROM BillingAccounts
     WHERE OwnerUserId = p_ownerUserId
     ORDER BY CreatedAtUtc DESC
     FETCH FIRST 1 ROW ONLY;
END;
/

CREATE OR REPLACE PROCEDURE BillingAccount_SetProviderRefs (
  p_id                IN RAW,
  p_paddleCustomerRef IN NVARCHAR2 DEFAULT NULL,
  p_result            OUT SYS_REFCURSOR) AS
  v_rows NUMBER;
BEGIN
  UPDATE BillingAccounts
     SET PaddleCustomerRef = COALESCE(p_paddleCustomerRef, PaddleCustomerRef),
         UpdatedAtUtc = SYS_EXTRACT_UTC(SYSTIMESTAMP)
   WHERE Id = p_id;
  v_rows := SQL%ROWCOUNT;
  OPEN p_result FOR SELECT v_rows AS Affected FROM dual;
END;
/

-- ---------------------------------------------------------------------------------------------------
-- Subscriptions
-- ---------------------------------------------------------------------------------------------------
-- ONE TRIAL PER ACCOUNT, decided here and not by each caller: a request for 'trialing' WITH a trial end, on an
-- account that has EVER had a subscription with a trial end, is stored as 'incomplete' with no trial.
-- 'incomplete' is not a live status, so it grants nothing until a payment webhook activates it — cancelling
-- and subscribing again cannot repeat a trial. A free plan's 'trialing' with no trial end is unaffected.
CREATE OR REPLACE PROCEDURE Subscription_Create (
  p_billingAccountId IN RAW,
  p_planId           IN RAW,
  p_status           IN NVARCHAR2 DEFAULT N'trialing',
  p_trialEndsAtUtc   IN TIMESTAMP_UNCONSTRAINED DEFAULT NULL,
  p_result           OUT SYS_REFCURSOR) AS
  v_id     RAW(16) := SYS_GUID();
  v_status NVARCHAR2(20) := NVL(p_status, N'trialing');
  v_trial  TIMESTAMP(3) := p_trialEndsAtUtc;
  v_n      NUMBER;
BEGIN
  IF v_status = N'trialing' AND p_trialEndsAtUtc IS NOT NULL THEN
    SELECT COUNT(*) INTO v_n FROM Subscriptions
     WHERE BillingAccountId = p_billingAccountId AND TrialEndsAtUtc IS NOT NULL;
    IF v_n > 0 THEN
      v_status := N'incomplete';
      v_trial := NULL;
    END IF;
  END IF;

  INSERT INTO Subscriptions (Id, BillingAccountId, PlanId, Status, TrialEndsAtUtc)
  VALUES (v_id, p_billingAccountId, p_planId, v_status, v_trial);
  OPEN p_result FOR SELECT CAST(v_id AS RAW(16)) AS Id FROM dual;
END;
/

CREATE OR REPLACE PROCEDURE Subscription_UpdateStatus (
  p_id                     IN RAW,
  p_status                 IN NVARCHAR2,
  p_provider               IN NVARCHAR2 DEFAULT NULL,
  p_providerSubscriptionId IN NVARCHAR2 DEFAULT NULL,
  p_currentPeriodStartUtc  IN TIMESTAMP_UNCONSTRAINED DEFAULT NULL,
  p_currentPeriodEndUtc    IN TIMESTAMP_UNCONSTRAINED DEFAULT NULL,
  p_result                 OUT SYS_REFCURSOR) AS
  v_rows NUMBER;
BEGIN
  UPDATE Subscriptions
     SET Status = p_status,
         Provider = COALESCE(p_provider, Provider),
         ProviderSubscriptionId = COALESCE(p_providerSubscriptionId, ProviderSubscriptionId),
         CurrentPeriodStartUtc = COALESCE(p_currentPeriodStartUtc, CurrentPeriodStartUtc),
         CurrentPeriodEndUtc = COALESCE(p_currentPeriodEndUtc, CurrentPeriodEndUtc),
         CanceledAtUtc = CASE WHEN p_status = N'canceled' THEN SYS_EXTRACT_UTC(SYSTIMESTAMP) ELSE CanceledAtUtc END,
         UpdatedAtUtc = SYS_EXTRACT_UTC(SYSTIMESTAMP)
   WHERE Id = p_id;
  v_rows := SQL%ROWCOUNT;
  OPEN p_result FOR SELECT v_rows AS Affected FROM dual;
END;
/

CREATE OR REPLACE PROCEDURE Subscription_GetActiveByAccount (
  p_billingAccountId IN RAW,
  p_result           OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR
    SELECT s.Id, s.BillingAccountId, s.PlanId, p.Code AS PlanCode, p.Name AS PlanName,
           p.FeaturesJson, s.Status, s.Provider, s.ProviderSubscriptionId,
           s.CurrentPeriodStartUtc, s.CurrentPeriodEndUtc, s.TrialEndsAtUtc, s.CancelAtPeriodEnd
      FROM Subscriptions s
      JOIN Plans p ON p.Id = s.PlanId
     WHERE s.BillingAccountId = p_billingAccountId
       AND s.Status IN (N'trialing', N'active', N'past_due')
     ORDER BY s.CreatedAtUtc DESC
     FETCH FIRST 1 ROW ONLY;
END;
/

-- A payment webhook finds a subscription by what the provider calls it, and links one to that name.
CREATE OR REPLACE PROCEDURE Subscription_GetByProviderRef (
  p_provider    IN NVARCHAR2,
  p_providerRef IN NVARCHAR2,
  p_result      OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR
    SELECT s.Id, s.BillingAccountId, s.PlanId, p.Code AS PlanCode, p.Name AS PlanName,
           p.FeaturesJson, s.Status, s.Provider, s.ProviderSubscriptionId,
           s.CurrentPeriodStartUtc, s.CurrentPeriodEndUtc, s.TrialEndsAtUtc, s.CancelAtPeriodEnd
      FROM Subscriptions s
      JOIN Plans p ON p.Id = s.PlanId
     WHERE s.Provider = p_provider AND s.ProviderSubscriptionId = p_providerRef
     ORDER BY s.CreatedAtUtc DESC
     FETCH FIRST 1 ROW ONLY;
END;
/

CREATE OR REPLACE PROCEDURE Subscription_SetProviderRef (
  p_id          IN RAW,
  p_provider    IN NVARCHAR2,
  p_providerRef IN NVARCHAR2,
  p_result      OUT SYS_REFCURSOR) AS
  v_rows NUMBER;
BEGIN
  UPDATE Subscriptions
     SET Provider = p_provider,
         ProviderSubscriptionId = p_providerRef,
         UpdatedAtUtc = SYS_EXTRACT_UTC(SYSTIMESTAMP)
   WHERE Id = p_id;
  v_rows := SQL%ROWCOUNT;
  OPEN p_result FOR SELECT v_rows AS Affected FROM dual;
END;
/

-- ---------------------------------------------------------------------------------------------------
-- Invoices
-- ---------------------------------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE Invoice_Create (
  p_billingAccountId IN RAW,
  p_subscriptionId   IN RAW DEFAULT NULL,
  p_amount           IN NUMBER,
  p_currency         IN CHAR DEFAULT 'TRY',
  p_dueAtUtc         IN TIMESTAMP_UNCONSTRAINED DEFAULT NULL,
  p_result           OUT SYS_REFCURSOR) AS
  v_id RAW(16) := SYS_GUID();
BEGIN
  INSERT INTO Invoices (Id, BillingAccountId, SubscriptionId, Amount, Currency, Status, DueAtUtc)
  VALUES (v_id, p_billingAccountId, p_subscriptionId, p_amount, NVL(p_currency, 'TRY'), N'open', p_dueAtUtc);
  OPEN p_result FOR SELECT CAST(v_id AS RAW(16)) AS Id FROM dual;
END;
/

CREATE OR REPLACE PROCEDURE Invoice_MarkPaid (
  p_id                IN RAW,
  p_providerInvoiceId IN NVARCHAR2 DEFAULT NULL,
  p_paidAtUtc         IN TIMESTAMP_UNCONSTRAINED DEFAULT NULL,
  p_result            OUT SYS_REFCURSOR) AS
  v_rows NUMBER;
BEGIN
  UPDATE Invoices
     SET Status = N'paid',
         PaidAtUtc = COALESCE(p_paidAtUtc, SYS_EXTRACT_UTC(SYSTIMESTAMP)),
         ProviderInvoiceId = COALESCE(p_providerInvoiceId, ProviderInvoiceId)
   WHERE Id = p_id AND Status <> N'paid';
  v_rows := SQL%ROWCOUNT;
  OPEN p_result FOR SELECT v_rows AS Affected FROM dual;
END;
/

CREATE OR REPLACE PROCEDURE Invoice_ListByAccount (
  p_billingAccountId IN RAW,
  p_result           OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR
    SELECT Id, BillingAccountId, SubscriptionId, "Number", Amount, Currency, Status,
           DueAtUtc, PaidAtUtc, ProviderInvoiceId, PdfPath, CreatedAtUtc
      FROM Invoices
     WHERE BillingAccountId = p_billingAccountId
     ORDER BY CreatedAtUtc DESC;
END;
/

-- ---------------------------------------------------------------------------------------------------
-- Payment methods
-- ---------------------------------------------------------------------------------------------------
CREATE OR REPLACE PROCEDURE PaymentMethod_Upsert (
  p_billingAccountId  IN RAW,
  p_provider          IN NVARCHAR2,
  p_providerMethodRef IN NVARCHAR2,
  p_brand             IN NVARCHAR2 DEFAULT NULL,
  p_last4             IN CHAR DEFAULT NULL,
  p_expMonth          IN NUMBER DEFAULT NULL,
  p_expYear           IN NUMBER DEFAULT NULL,
  p_isDefault         IN NUMBER DEFAULT 0,
  p_result            OUT SYS_REFCURSOR) AS
  v_rows NUMBER;
BEGIN
  -- Made the default: the account's other methods stop being it first.
  IF p_isDefault = 1 THEN
    UPDATE PaymentMethods SET IsDefault = 0 WHERE BillingAccountId = p_billingAccountId;
  END IF;

  MERGE INTO PaymentMethods t
  USING (SELECT p_billingAccountId AS BillingAccountId, p_provider AS Provider, p_providerMethodRef AS ProviderMethodRef FROM dual) s
     ON (t.BillingAccountId = s.BillingAccountId AND t.Provider = s.Provider AND t.ProviderMethodRef = s.ProviderMethodRef)
  WHEN MATCHED THEN
    UPDATE SET t.Brand = p_brand, t.Last4 = p_last4, t.ExpMonth = p_expMonth, t.ExpYear = p_expYear, t.IsDefault = NVL(p_isDefault, 0)
  WHEN NOT MATCHED THEN
    INSERT (BillingAccountId, Provider, ProviderMethodRef, Brand, Last4, ExpMonth, ExpYear, IsDefault)
    VALUES (p_billingAccountId, p_provider, p_providerMethodRef, p_brand, p_last4, p_expMonth, p_expYear, NVL(p_isDefault, 0));
  v_rows := SQL%ROWCOUNT;
  OPEN p_result FOR SELECT v_rows AS Affected FROM dual;
END;
/

CREATE OR REPLACE PROCEDURE PaymentMethod_ListByAccount (
  p_billingAccountId IN RAW,
  p_result           OUT SYS_REFCURSOR) AS
BEGIN
  OPEN p_result FOR
    SELECT Id, BillingAccountId, Provider, ProviderMethodRef, Brand, Last4, ExpMonth, ExpYear, IsDefault, CreatedAtUtc
      FROM PaymentMethods
     WHERE BillingAccountId = p_billingAccountId
     ORDER BY IsDefault DESC, CreatedAtUtc DESC;
END;
/

-- ---------------------------------------------------------------------------------------------------
-- The webhook journal
-- ---------------------------------------------------------------------------------------------------
-- Record a provider webhook and say whether it must be processed. The row is a CLAIM; only ProcessedAtUtc
-- makes it final:
--   new event                                 -> 1 (process)
--   processed                                 -> 0 (skip)
--   unprocessed, claimed < p_leaseSeconds ago -> 0 (another delivery is on it — several deliveries at once
--                                                still yield exactly ONE "process")
--   unprocessed, claim older than the lease   -> 1 (claimed again: the earlier attempt failed or died)
-- Recognising a repeat by RECEIPT alone would discard the provider's retry of an event whose processing
-- threw, and the event (an activation, a cancellation) would be lost for good.
CREATE OR REPLACE PROCEDURE BillingWebhookEvent_TryRecord (
  p_provider        IN NVARCHAR2,
  p_providerEventId IN NVARCHAR2,
  p_type            IN NVARCHAR2 DEFAULT NULL,
  p_payload         IN NCLOB DEFAULT NULL,
  p_leaseSeconds    IN NUMBER DEFAULT 60,
  p_result          OUT SYS_REFCURSOR) AS
  v_now    TIMESTAMP(3) := SYS_EXTRACT_UTC(SYSTIMESTAMP);
  v_n      NUMBER;
  v_answer NUMBER := 0;
BEGIN
  -- Seen before but never processed, and its claim has gone stale: take the claim over (of several callers
  -- at once exactly one UPDATE matches) and process it.
  UPDATE BillingWebhookEvents
     SET ReceivedAtUtc = v_now
   WHERE Provider = p_provider AND ProviderEventId = p_providerEventId
     AND ProcessedAtUtc IS NULL
     AND ReceivedAtUtc <= v_now - NUMTODSINTERVAL(NVL(p_leaseSeconds, 60), 'SECOND');

  IF SQL%ROWCOUNT = 1 THEN
    v_answer := 1;
  ELSE
    SELECT COUNT(*) INTO v_n FROM BillingWebhookEvents WHERE Provider = p_provider AND ProviderEventId = p_providerEventId;
    IF v_n = 0 THEN
      BEGIN
        INSERT INTO BillingWebhookEvents (Provider, ProviderEventId, Type, Payload)
        VALUES (p_provider, p_providerEventId, p_type, p_payload);
        v_answer := 1;
      EXCEPTION
        WHEN DUP_VAL_ON_INDEX THEN v_answer := 0;   -- another delivery of the same event recorded it in between
      END;
    END IF;
  END IF;

  OPEN p_result FOR SELECT CAST(v_answer AS NUMBER(10)) AS Answer FROM dual;
END;
/

-- Give up the claim on an event whose processing FAILED, so the provider's retry is processed at once
-- instead of waiting out the lease. A processed event is never touched.
CREATE OR REPLACE PROCEDURE BillingWebhookEvent_Release (
  p_provider        IN NVARCHAR2,
  p_providerEventId IN NVARCHAR2,
  p_result          OUT SYS_REFCURSOR) AS
  v_rows NUMBER;
BEGIN
  DELETE FROM BillingWebhookEvents
   WHERE Provider = p_provider AND ProviderEventId = p_providerEventId AND ProcessedAtUtc IS NULL;
  v_rows := SQL%ROWCOUNT;
  OPEN p_result FOR SELECT v_rows AS Affected FROM dual;
END;
/

CREATE OR REPLACE PROCEDURE BillingWebhookEvent_MarkProcessed (
  p_provider        IN NVARCHAR2,
  p_providerEventId IN NVARCHAR2,
  p_result          OUT SYS_REFCURSOR) AS
  v_rows NUMBER;
BEGIN
  UPDATE BillingWebhookEvents
     SET ProcessedAtUtc = SYS_EXTRACT_UTC(SYSTIMESTAMP)
   WHERE Provider = p_provider AND ProviderEventId = p_providerEventId;
  v_rows := SQL%ROWCOUNT;
  OPEN p_result FOR SELECT v_rows AS Affected FROM dual;
END;
/
