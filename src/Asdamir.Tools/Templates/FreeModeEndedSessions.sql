-- Sessions that were ended stay ended after a restart (Asdamir Tools). Free mode: everything is in this app's OWN
-- database.
--
-- dbo.Users.SessionsEndedAtUtc has said since "the proof of an existing second step" when a user's sessions were last
-- ended, and a renewal is refused by it. The ACCESS token was refused from the Gateway's memory only: after a restart
-- a token of an ended session worked again until it expired. The Gateway now reads that same moment
-- (Auth/AppAdministration.cs, AppAdminSessions): when it starts and every half minute.
--
-- Nothing is added to a table: there is one moment per user, the last one, and it goes with the user. The Gateway asks
-- only for the moments a living access token can be older than, and forgets the others.
--
-- An app generated before this file existed adds it to its db/migrations and runs `asdamir db apply` BEFORE the new
-- Gateway starts. Running it again changes nothing.
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- Whose sessions were ended in the last @withinMinutes. NowUtc is this server's clock: the Gateway issues its tokens
-- by its own, and the two need not agree.
CREATE OR ALTER PROCEDURE dbo.EndedSession_List
    @withinMinutes INT
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @now DATETIME2(7) = SYSUTCDATETIME();
    SELECT Id AS UserId, SessionsEndedAtUtc, @now AS NowUtc
      FROM dbo.Users
     WHERE SessionsEndedAtUtc > DATEADD(MINUTE, -@withinMinutes, @now);
END
GO
