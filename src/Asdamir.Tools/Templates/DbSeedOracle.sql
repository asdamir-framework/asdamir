-- Generated app — OWN database seed (demo data only), for ORACLE.
--
-- No management or reference data here (no settings, no texts, no users / roles / permissions) — that all
-- lives in AsdamirVault. Just a couple of demo rows so a freshly created app shows something. Adds them only
-- while the table is empty.
SET DEFINE OFF

DECLARE
  v_n NUMBER;
BEGIN
  SELECT COUNT(*) INTO v_n FROM DemoItems;
  IF v_n = 0 THEN
    INSERT INTO DemoItems (Name, IsActive) VALUES (N'Demo item 1', 1);
    INSERT INTO DemoItems (Name, IsActive) VALUES (N'Demo item 2', 1);
  END IF;
END;
/
