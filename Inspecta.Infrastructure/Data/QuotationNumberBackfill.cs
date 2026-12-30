namespace Inspecta.Infrastructure.Data;

/// <summary>
/// The data step of the migration that introduced taken quotation numbers: every number already on a quotation is registered for its request, so a
/// colleague cannot use it again. When two requests of a company already share one, the quotation that was sent (or else the older one) keeps it;
/// no quotation is changed. The numbers the system gives to jobs without a quotation (MD-, DC-, CT-) are left out. Written in SQL both PostgreSQL
/// and SQLite understand, so a test runs exactly what production runs.
/// </summary>
public static class QuotationNumberBackfill
{
    /// <summary>
    /// Compares as <c>TakenQuotationNumber.KeyOf</c> does, for a revision of two digits (<c>rev01</c>), the way the system writes it. The numbers in
    /// production were read before the release: none is written another way.
    /// </summary>
    public const string RegisterExistingNumbers = """
        INSERT INTO "TakenQuotationNumbers" ("ManagerId", "Key", "Number", "RequestId", "TakenById", "TakenAt")
        SELECT ranked."ManagerId", ranked."Key", ranked."Number", ranked."RequestId", ranked."TakenById", ranked."TakenAt"
        FROM (
            SELECT keyed.*, ROW_NUMBER() OVER (
                PARTITION BY keyed."ManagerId", keyed."Key"
                ORDER BY CASE WHEN keyed."SentAt" IS NULL THEN 1 ELSE 0 END, keyed."TakenAt", keyed."RequestId") AS "Place"
            FROM (
                SELECT plain.*, UPPER(REPLACE(plain."Number", ' ', '')) AS "Key"
                FROM (
                    SELECT r."ManagerId", q."RequestId", COALESCE(r."CoordinatorId", q."CreatedBy") AS "TakenById", q."CreatedAt" AS "TakenAt", q."SentAt",
                           CASE WHEN LENGTH(TRIM(q."RequestNumber")) > 5
                                 AND UPPER(SUBSTR(TRIM(q."RequestNumber"), LENGTH(TRIM(q."RequestNumber")) - 4, 3)) = 'REV'
                                 AND SUBSTR(TRIM(q."RequestNumber"), LENGTH(TRIM(q."RequestNumber")) - 1, 1) IN ('0','1','2','3','4','5','6','7','8','9')
                                 AND SUBSTR(TRIM(q."RequestNumber"), LENGTH(TRIM(q."RequestNumber")), 1) IN ('0','1','2','3','4','5','6','7','8','9')
                                 AND UPPER(SUBSTR(TRIM(q."RequestNumber"), LENGTH(TRIM(q."RequestNumber")) - 5, 1))
                                   = LOWER(SUBSTR(TRIM(q."RequestNumber"), LENGTH(TRIM(q."RequestNumber")) - 5, 1))
                                THEN RTRIM(SUBSTR(TRIM(q."RequestNumber"), 1, LENGTH(TRIM(q."RequestNumber")) - 5), ' -/_.,')
                                ELSE TRIM(q."RequestNumber") END AS "Number"
                    FROM "Quotes" q
                    JOIN "Requests" r ON r."Id" = q."RequestId"
                    WHERE r."ManagerId" IS NOT NULL
                      AND TRIM(COALESCE(q."RequestNumber", '')) <> ''
                      AND LENGTH(TRIM(q."RequestNumber")) <= 64
                      AND q."RequestNumber" <> COALESCE(q."QuotationNumber", '') || ' rev01'
                ) plain
            ) keyed
        ) ranked
        WHERE ranked."Place" = 1
          AND NOT EXISTS (SELECT 1 FROM "TakenQuotationNumbers" t WHERE t."ManagerId" = ranked."ManagerId" AND t."Key" = ranked."Key");
        """;
}
