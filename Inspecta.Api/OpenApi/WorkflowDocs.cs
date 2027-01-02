using System.Globalization;
using Inspecta.Api.Controllers;
using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Inspecta.Api.OpenApi;

/// <summary>
/// One Swagger section for the whole request and quotation workflow: its endpoints are listed in the order a coordinator
/// uses them, each titled with its step and a short how-to.
/// </summary>
public static class WorkflowDocs
{
    public const string Tag = "Requests & Quotations";
    internal const string OrderExtension = "x-workflow-order";

    private sealed record Step(double Order, string Title, string Guide);

    private static readonly Dictionary<string, Step> Steps = new()
    {
        [Key<RequestsController>(nameof(RequestsController.List))] = new(1, "Step 1 · List requests",
            """
            **When:** the coordinator opens the app. Emails that look like work arrive as requests, the others as "maybe".
            **How:** `GET /requests` shows real requests. Add `triage=maybe` for the maybe tab, `status=quote_draft` (or any status) to filter, `q=` to search, `page`/`pageSize` to page.
            Requests whose quotation is already open leave this list and continue in step 5 (ask for them with an explicit `status` if you need them).
            A request from a known client already has the client, its saved location and (when the email names them) its machines filled in: use `GET /requests/{requestId}/suggestions` for the less sure ones.
            **Next:** open one (step 3), or confirm a maybe (step 2).
            """),
        [Key<RequestsController>(nameof(RequestsController.Create))] = new(1.1, "Step 1b · Create a request by hand",
            """
            **When:** a request did not come by email. It is then visible to the whole team.
            **How:** send the client, location and equipment items. Email requests are created automatically; you do not call this for them.
            """),
        [Key<RequestsController>(nameof(RequestsController.AssignWithoutQuotation))] = new(1.12, "Step 1b1 · Client with a contract: assign an inspector straight away",
            """
            **When:** the request is new (`request_received`) and its client has a contract (`client.hasContract`), with the client and the location filled in. The request then has **`canAssignWithoutQuotation: true`**: offer "Assign an inspector" next to the quotation.
            **How:** `POST /requests/{requestId}/assign-without-quotation` with `inspectorId`, `scheduledAt` and an optional `note`. There is **no quotation**: the request becomes `assigned` with `kind: contract` (and a placeholder accepted quotation of price 0, number `CT-...`, so it shows in the Quotation queue). The inspector starts it from the queue (step 5) and may add machines found on site (step 8d). The inspector must belong to the team and not be on leave. `409 no_contract` for a client without a contract, `409 not_assignable` when the request is not in that stage. Coordinator that owns the request, technical manager, Admin.
            """),
        [Key<RequestsController>(nameof(RequestsController.CreateManDay))] = new(1.15, "Step 1b2 · Create a man day",
            """
            **When:** a client phones or emails asking for an inspector on a day, with no list of machines. **Who:** the coordinator (the technical manager and Admin too).
            **How:** `POST /requests/man-day` with `clientId` (a registered client), `inspectorId`, `scheduledAt` (the day), an optional `location` (the client's when left out) and `note`. The job is created `assigned` with `kind: man_day` and no machines, and shows in the Quotation queue for the inspector and the coordinator. The inspector starts it (queue step 5), adds the machines found on site (queue step 8c; new ones are registered for the client at once) and certifies them. The inspector must belong to the client's team and not be on leave.
            **Quotation:** `prepareQuotation: true` also opens its quotation as a draft with one "Man day" row; left out, there is no quotation (one can be opened at any time with step 11). The quotation has its own life: price it (step 7), send it (step 9) and record the answer whenever you like, before, during or after the inspection; **none of it moves the job**. The invoice is made when the client accepts. A man day has no original email, so type the client's address in `sentTo`; without one the quotation is only marked as sent. When no quotation is needed: step 11d.
            """),
        [Key<RequestsController>(nameof(RequestsController.Summary))] = new(1.2, "Step 1c · Tab counts",
            "**How:** `GET /requests/summary` returns the number of requests, maybe emails and requests per status, for the tab badges."),
        [Key<RequestsController>(nameof(RequestsController.Confirm))] = new(2, "Step 2 · Confirm a maybe email",
            """
            **When:** an email in the maybe tab is really a request.
            **How:** the normal way is to register the sender under a client: `POST /clients/{clientId}/emails` with `{ "pattern": "buyer@alnoor.com" }` (or a domain). Every waiting maybe from that sender becomes a request of the client by itself (`promotedRequests` says how many). `POST /requests/{requestId}/confirm` (no body) does the same for one email, but only when its sender already belongs to a client: otherwise it answers `409 client_required`. The emails of the client's contacts and its certificates email are recognised too. A maybe nobody handles is deleted after a week; delete one yourself with `DELETE /requests/{requestId}`.
            """),
        [Key<RequestsController>(nameof(RequestsController.GetById))] = new(3, "Step 3 · Open a request",
            """
            **How:** `GET /requests/{requestId}`. Keep its `updatedAt`: send it back as `expectedUpdatedAt` when saving (step 4) to avoid overwriting newer changes.
            The original mail is under `GET /requests/{requestId}/email` (listed under the extras).
            """),
        [Key<RequestsController>(nameof(RequestsController.GetEmail))] = new(23.5, "Extra · Read the original email",
            "**How:** `GET /requests/{requestId}/email` returns the email the request was created from. `htmlBody` is untrusted sender content: render `textBody` or sanitize it."),
        [Key<RequestsController>(nameof(RequestsController.UpdateDetails))] = new(4, "Step 4 · Fill the request and open the quotation",
            """
            **When:** the coordinator completes the data of the request: client, location and every machine.
            **How:** send `clientName` (or `clientId`), `location`, optional `preferredDate`/`accessNotes` and the whole `items` list. Items with an `id` are updated, items without one are added, items left out are removed. New clients and machines are registered automatically.
            No flag is needed: as soon as the request is complete this same save opens the quotation (`"prepareQuotation": false` only saves, `true` refuses an incomplete request with `409`). The request then leaves the request list and the response has a `quotation` with its `id`, the machines with empty prices and `missingPrices`. Pressing it again refreshes the draft and keeps the prices already typed.
            **Incomplete data:** a save that is not complete yet is just saved, and no quotation is opened. With `prepareQuotation: true` it is refused with `409 request_incomplete` naming the missing fields. A request whose quotation was sent can no longer be edited.
            **Man day:** `manDayDays` (1 to 365 days of one inspector; `0` removes it; left out keeps it) adds a "Man day" line to the quotation, priced per day in step 7 with `manDayPricePiastres`. The request answers `manDayDays`.
            **Next:** price the machines (step 7).
            """),
        [Key<QuotationsController>(nameof(QuotationsController.List))] = new(5, "Step 5 · List my quotations",
            """
            **When:** the coordinator wants to pick a quotation to work on.
            **How:** `GET /quotations?stage=draft` for the ones still being prepared. Other stages: `sent` (waiting for the client), `accepted`, `rejected`. Use `q=` to search and `page`/`pageSize` to page. Only the newest revision of each request is shown unless `includeSuperseded=true`.
            Pick a row with `canEdit: true`; its `requestId` and `id` are used by the next steps. After acceptance the same list shows who got the job (`inspectorName`, `scheduledAt`) and can be filtered with `assigned` and `inspectorId` (see the Quotation queue section).
            Every price comes with its `currency`. `workDoneNotSent: true` marks a man day whose inspection is finished while its quotation is still a draft; `?workDoneNotSent=true` lists only those.
            """),
        [Key<QuotesController>(nameof(QuotesController.Get))] = new(6, "Step 6 · Open a quotation",
            """
            **How:** `GET /requests/{requestId}/quotes/{quoteId}` returns the pricing **`table`** (`headings`, `rows`, `currency` and the `currencies` to choose from, `rowsWithoutAmount`), notes, scope, the emails sent for it and `canEdit`. `table.isSaved` is false until a table was saved once; the rows then come from the machines of the request.
            `machinesToAdd`: the machines of the job that have no row yet, to offer as ready rows. `suggestedScope`: what the scope box starts with. Neither is saved by itself. `currency` is the currency of every amount of the quotation.
            """),
        [Key<QuotesController>(nameof(QuotesController.Update))] = new(7, "Step 7 · Price the machines and save the draft",
            """
            **When:** the coordinator writes the prices. Save as often as needed while `canEdit` is true.
            **How:** send the whole **`table`**: `rows` (1 to 100), each with a free `description`, `unit` and `quantity` (text), a price as `unitPricePiastres` or `unitPriceText`, and, only when it is not quantity times price, `amountPiastres` or a word in `amountText` (such as "Included", which counts as 0). `requestItemId` links a row to a machine of the job. `headings`: the five editable column titles; the last column is always the amount. `currency`: one for the whole quotation. Headings or currency left out keep what is there. A row may wait without an amount, but sending needs one in every row. Plus `validForDays`, `scopeOfWork`, `notes`, `message`, `proposalNumber` and `contactName`.
            **The earlier way** still works while no table was saved (`409 pricing_table_used` after that, `409 pricing_table_required` for a man day): send `items` (every machine of the request exactly once, `unitPricePiastres` may stay empty while drafting; 1 EGP = 100 piastres), plus `validForDays`, `scopeOfWork`, `notes`, `message`, `proposalNumber` and `contactName`.
            **Man day:** when the request asks for a man day (`manDayDays`), the quotation has one more line (`type: "Man day"`, `pricingUnit: "Per Day"`, `quantity` = the days, no `requestItemId`): price it with `manDayPricePiastres` (price of one day). It is part of the total, the PDF and the email, and must be priced before sending.
            **Result:** the total is calculated by the server; `missingPrices` lists the machines still without a price.
            """),
        [Key<QuotesController>(nameof(QuotesController.Pdf))] = new(8, "Step 8 · Preview the PDF",
            "**How:** `GET /requests/{requestId}/quotes/{quoteId}/pdf` returns the PDF the client would receive. Works on drafts too; nothing is sent."),
        [Key<QuotesController>(nameof(QuotesController.PreviewEmail))] = new(8.5, "Step 8b · Preview the email (and edit it)",
            """
            **When:** before Send (step 9) or Accept (step 10), to show the coordinator the email that carries the PDF. **How:** `GET /requests/{requestId}/quotes/{quoteId}/email?action=send` (offer or counter offer, the default) or `?action=accept`. Sends nothing.
            The email comes **ready to send**: `to` (the sender of the original request), `cc`, `subject` (`Re: ...`), `body` (greeting, the machines, the total, the validity, the sign-off), `from` (the coordinator's mailbox), `attachmentName` and `pdfUrl` to open the attached quotation. **`bodyHtml`** is the email as the client sees it (the text, then the **signature**: name, job title, phone, email, address, the company logo and website, then the email being answered, quoted): show it in a web view. `body` is only the text the coordinator edits; the signature and the quoted email are added automatically when it goes out. `canSend` and `blockers[]` say whether Send works and why not (a price missing, no mailbox, no address to send to). `emailEnabled` is false while emailing is switched off: Send then only changes the quotation.
            **Edit:** the coordinator changes `to`, `cc` (up to 10), `subject` and `body` on screen (nothing is saved) and sends them back in step 9 or 10. **The PDF cannot be edited here.**
            """),
        [Key<QuotesController>(nameof(QuotesController.Send))] = new(9, "Step 9 · Send the offer",
            """
            **When:** every machine is priced and the preview looks right. Use it for the first offer and for a counter offer. The request becomes `quote_sent` for the first offer and **`counter_offer_sent`** for a revision (the second or later), so the coordinator can tell them apart. Sending an offer clears what the client wrote back about the previous one.
            **How:** the body is **optional** (without one it sends the suggestion of step 8b): `{ "sentTo": "client@mail.com", "cc": ["boss@mail.com"], "subject": "...", "message": "the whole text" }`, each field replaces the suggestion. The PDF is emailed as a reply to the sender of the original email (to `sentTo` when it is given; a request that did not come from an email is only marked sent unless `sentTo` is given). Wrong addresses answer `400` and nothing is sent. The quotation becomes sent and the request `quote_sent` only after the mail server accepted the message; on `502` nothing changed and you can retry.
            **Then the client answers:** accept (step 10), ask for different prices (step 11, or step 11b by hand) or refuse (step 12).
            """),
        [Key<QuotesController>(nameof(QuotesController.Accept))] = new(10, "Step 10 · Accept",
            """
            **When:** the offer is agreed. Works on a draft (it is sent at the same time, so every machine needs a price) and on a sent quotation (`quote_sent`, `counter_offer_sent` or `client_countered`).
            **How:** the same optional body as step 9 (`sentTo`, `cc`, `subject`, `message`; preview it with `?action=accept` in step 8b). The quotation is closed as `accepted`, the request becomes `unassigned` and the PDF is emailed to the client.
            **Next:** the quotation appears in the **Quotation queue** section, where it is given to an inspector.
            """),
        [Key<QuotesController>(nameof(QuotesController.Create))] = new(11, "Step 11 · Counter offer",
            """
            **When:** the client answered a sent offer with other prices (the request is `quote_sent`, `counter_offer_sent` or `client_countered`).
            **How:** `POST /requests/{requestId}/quotes` (optional `validForDays`). It creates the next revision with the previous prices and replaces the old one in the lists. Change the prices with step 7, preview with step 8 and send it with step 9: the request then becomes `counter_offer_sent`.
            Also used to open a quotation by hand, but step 4 with `prepareQuotation` already does that.
            """),
        [Key<QuotesController>(nameof(QuotesController.Reopen))] = new(11.1, "Step 11b · Take a sent quotation back (reopen)",
            """
            **When:** the price was talked over by phone, or the coordinator just wants to change a quotation that was sent, without waiting for the client's mail.
            **How:** `POST /requests/{requestId}/quotes/{quoteId}/reopen` on the sent quotation (no body). It opens a new revision (`rev02`, `rev03`...) with the same prices, marks the sent one as replaced (it stays as history) and the request goes back to `quote_draft`: the quotation shows again with the quotations being prepared (`GET /quotations?stage=draft`). Works while the request is `quote_sent`, `counter_offer_sent` or `client_countered`; `409` otherwise (never sent, already accepted or rejected, or already replaced).
            **Next:** change the prices (step 7), preview (step 8) and send it (step 9): it goes out as a counter offer and the request becomes `counter_offer_sent`.
            """),
        [Key<QuotesController>(nameof(QuotesController.DismissReply))] = new(11.2, "Step 11c · Dismiss the client's reply",
            """
            **When:** the client answered a sent quotation by email (the request is `client_countered`) but the answer changes nothing: a thank-you, a question already answered.
            **How:** `POST /requests/{requestId}/quotes/{quoteId}/dismiss-reply` (no body). The replies are cleared, marked read, and the request goes back to waiting for the client: `quote_sent` (`counter_offer_sent` for a revision). `409` when there is no reply to dismiss. Accepting, rejecting or sending the next offer clears the replies too.
            **How the replies arrive:** an email that **replies to a quotation email we sent** is not imported as a new request or maybe. It is kept with the request and shows in `clientReplies` of the current quotation (`GET /requests/{requestId}/quotes/{quoteId}`: `fromAddress`, `fromName`, `subject`, `receivedAt`, the new `text`, the `html` and the attachments' names). The request goes to `client_countered` (any other stage only gets `hasUnreadClientReply: true`). Out-of-office replies and bounces are ignored. Then: take the quotation back (step 11b), accept (step 10), reject (step 12) or dismiss it (this step).
            """),
        [Key<QuotesController>(nameof(QuotesController.NotNeeded))] = new(11.3, "Step 11d · A man day that needs no quotation",
            """
            **When:** the coordinator decides that a man day's draft will never be sent. **How:** `POST /requests/{requestId}/quotes/{quoteId}/not-needed` (no body). The draft is closed as `rejected` with `clientReply: "No quotation needed."`, nothing is emailed, there is no invoice and the job goes on. `409 not_a_man_day_draft` for a quotation that was sent or for any other request. Changed your mind: `POST /requests/{requestId}/quotes` opens the same draft again, with its rows and number.
            """),
        [Key<RequestsController>(nameof(RequestsController.Reject))] = new(12, "Step 12 · Reject",
            """
            **When:** the request is turned down, at any stage before acceptance.
            **How:** body `{ "reason": "..." }` (required). The open quotation is closed as `rejected` and the request becomes `quote_rejected`. **No email is sent.**
            """),

        [Key<QuotesController>(nameof(QuotesController.List))] = new(20, "Extra · All revisions of one request",
            "**How:** `GET /requests/{requestId}/quotes` returns every revision of the request, oldest first. For the day-to-day list use step 5."),
        [Key<QuotesController>(nameof(QuotesController.Decision))] = new(21, "Extra · Record the client's answer without an email",
            "**When:** the client answered by phone. Body `{ \"decision\": \"accepted\" | \"rejected\", \"note\": \"...\" }`. Nothing is emailed; prefer steps 10 and 12."),
        [Key<RequestsController>(nameof(RequestsController.DeleteMaybe))] = new(22, "Extra · Delete a maybe email",
            "**How:** `DELETE /requests/{requestId}`. Only maybe emails can be deleted."),
        [Key<RequestsController>(nameof(RequestsController.AddItem))] = new(23, "Extra · Add one machine",
            "Step 4 saves the whole list at once; use this only to add a single machine."),
        [Key<RequestsController>(nameof(RequestsController.UpdateItem))] = new(24, "Extra · Replace one machine",
            "Step 4 saves the whole list at once; use this only to change a single machine."),
        [Key<RequestsController>(nameof(RequestsController.RemoveItem))] = new(25, "Extra · Remove one machine",
            "Step 4 saves the whole list at once; use this only to remove a single machine."),
        [Key<RequestsController>(nameof(RequestsController.Transition))] = new(31, "After acceptance · Move the job forward",
            "Moves a job to `task_accepted` or `in_progress` (the inspector's own jobs). Quotation steps, the assignment and every **certificate** state (`certificate_submitted`, `certificate_returned`, `certificate_approved`, `sent_to_client`) are refused with `409`: those follow from the steps of the **Quotation queue** section (submit, approve-all, return-to-inspector, deliver-to-client), so a job never reaches review without its certificates."),
    };

    /// <summary>What happens to a quotation once the client accepted it: the queues, the inspector and the date.</summary>
    public const string QueueTag = "Quotation queue";

    private static readonly Dictionary<string, Step> QueueSteps = new()
    {
        [Key<QuotationQueueController>(nameof(QuotationQueueController.List))] = new(1, "Queue 1 · List the queue (one endpoint, filtered by status)",
            """
            **When:** a quotation was accepted (workflow step 10), and whenever the app shows the work after acceptance.
            **How:** `GET /quotation-queue?status=...`. `status` picks the queue; leave it out to get all of them, and every row says which one it is in with `queue`:
            - `status=unassigned`: accepted, waiting for an inspector (request status `unassigned`).
            - `status=assigned`: given to an inspector, inspection not finished (request status `assigned`, `task_accepted` or `in_progress`).
            - `status=certify`: inspection done, certificate being prepared, reviewed or sent (request status `certificate_submitted`, `certificate_returned`, `certificate_approved` or `sent_to_client`).
            - one part of `certify`: `status=review` (technical manager), `status=returned` (inspector), `status=approved` (coordinator), `status=delivered`.
            Other filters: `inspectorId`, `q` (client, quotation number, location), `managerId` (Admin), `page`/`pageSize`. Each row has `requestId`, the client, the location, the price, `inspectorName` and `scheduledAt`. Open a row with `GET /requests/{requestId}/quotes/{id}`.
            **The inspector's side:** an inspector gets only their own jobs here, **without prices** (`amountPiastres` is empty), so `unassigned` is always empty for them. Open one with `GET /requests/{requestId}` for the machines and the company data. The coordinator keeps full access to every quotation of their requests.
            **Next:** pick an inspector (queue 2) for an `unassigned` row.
            """),
        [Key<InspectorsController>(nameof(InspectorsController.List))] = new(2, "Queue 2 · Pick an inspector",
            """
            **How:** `GET /inspectors` returns the active inspectors of your team with `isOnLeave` and `activeJobs` (unfinished jobs they already have), so you can pick the least busy one that is available. Admin may add `managerId`.
            """),
        [Key<RequestsController>(nameof(RequestsController.Assign))] = new(3, "Queue 3 · Assign the job to an inspector",
            """
            **When:** the request is `unassigned`, or its quotation is still being prepared and it asks for a man day (`canAssignBeforeQuotation: true`): it then becomes `kind: man_day` and its draft stays open beside the job. One inspector gets the whole job. It can be called again, while the job has not started (`assigned` or `task_accepted`), to hand it to someone else.
            **How:** `POST /requests/{requestId}/assignment` with `inspectorId` (from queue 2), `scheduledAt` and an optional `note`. The request becomes `assigned` and the quotation moves from `status=unassigned` to `status=assigned`. The owning coordinator, a manager or Admin may do it; an inspector from another team or one on leave at that time is refused.
            """),
        [Key<QuotationQueueController>(nameof(QuotationQueueController.ChangeInspectionDate))] = new(4, "Queue 4 · Change the inspection date",
            """
            **When:** the inspection has to move. This is the only change an inspector can make to a job; the coordinator, a manager or Admin can do it too.
            **How:** `PUT /quotation-queue/{requestId}/inspection-date` with `scheduledAt` and an optional `note`. Allowed while the job is `assigned` or `task_accepted`; after the work started it is refused with `409`. The change is written to the request history.
            """),
        [Key<CertificationsController>(nameof(CertificationsController.Create))] = new(4.6, "Queue 4b · Create a certificate without a quotation",
            """
            **When:** an inspector (or the technical manager or Admin) inspects a machine for a client with no request and no quotation: the **Create certification** tab.
            **How:** `POST /certifications` with `clientId`, an optional `location` (the client's when left out) and `machines`: each one a registered machine (`equipmentId`) or a new one (`name`, `quantity`, `capacity`, `serialNumber`... like a request item). New machines are registered for the client, except **gears** (slings, shackles, hooks...: see `GET /certifications/machine-types`), which are not. Admin may pass `managerId`.
            The answer is the job's machine list (like `start-inspection`): the job is already `in_progress` with the caller as its inspector. Continue with steps 7 to 9 (open, save, submit each machine); when all are submitted the technical manager reviews it in the usual way (step 12). Coordinators get `403`.
            """),
        [Key<CertificationsController>(nameof(CertificationsController.Clients))] = new(4.55, "Queue 4a · Clients a certificate can be created for",
            "**How:** `GET /certifications/clients` (`id`, `name`, `location`). The technical manager and the admin get every client of their team; an **inspector** gets only the clients of the jobs assigned to them that are not finished (`assigned`, `task_accepted`, `in_progress`, `certificate_returned`). `POST /certifications` refuses any other client for an inspector with `403`. Coordinators get `403`."),
        [Key<CertificationsController>(nameof(CertificationsController.ClientMachines))] = new(4.56, "Queue 4a2 · Registered machines of that client",
            "**How:** `GET /certifications/clients/{clientId}/machines` lists the client's registered items (like `GET /equipment?clientId=`, which an inspector cannot call). `404` for a client that is not in the list of step 4a."),
        [Key<CertificationsController>(nameof(CertificationsController.MachineTypes))] = new(4.7, "Queue 4c · The machine kinds the catalogue knows",
            "**How:** `GET /certifications/machine-types` lists each kind (`name`, `aliases`, `standards`, `templateKey`, `templateName`) and `isGear`: a gear is inspected in numbers (a quantity and many serial numbers) and is not registered as an item. Offer it when a new machine is added."),
        [Key<CertificationsController>(nameof(CertificationsController.SerialLimits))] = new(4.8, "Queue 4d · How many serial numbers a certificate takes",
            "**How:** `GET /certifications/serial-limits`: `maxCharactersPerCertificate` (the printed serial box), `maxLengthPerSerialNumber` and `maxSerialNumbers` (for one division). A certificate whose `serialNumber` is longer is refused on save, so divide the machine first (step 8b)."),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.AvailableMachines))] = new(8.6, "Queue 8c · The client's machines not in the job yet",
            "**How:** `GET /quotation-queue/{requestId}/available-machines` lists the client's registered machines that are not in the job yet (same shape as `GET /equipment`). Offer them when someone adds a machine to the job."),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.AddMachine))] = new(8.7, "Queue 8d · Add a machine to the job",
            """
            **When:** the inspector finds another machine on site (or the coordinator adds one) while the job is under way: from `assigned` until the inspector submits (`assigned`, `task_accepted`, `in_progress`, `certificate_returned`). Also the way to fill a man day. **Who:** the inspector of the job, its coordinator, the technical manager, Admin.
            **How:** `POST /quotation-queue/{requestId}/machines` with either `equipmentId` (a registered machine of the client from step 8c) or the new machine's details (`name`, `quantity`, `type`, `capacity`, `serialNumber`, `manufacturer`, `model`, `location`, `issueDescription`). A **new machine is registered for the client at once** (gears are not), so it is in the client's list for good and can be certified. The answer is the machine list (`201`); fill and submit the new machine like any other. `400` for a machine of another client, `409` for one already in the job or a job that is not open.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.EditMachine))] = new(8.8, "Queue 8e · Change a machine of the job",
            "**How:** `PUT /quotation-queue/{requestId}/machines/{requestItemId}/details` with `name`, `quantity`, `type`, `capacity`, `serialNumber`, `manufacturer`, `model`, `location`, `issueDescription`. Same people and window as step 8d. `409 certificate_locked` once its certificate is submitted. Values the inspector already saved in the certificate form are not overwritten."),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.RemoveMachine))] = new(8.9, "Queue 8f · Remove a machine from the job",
            "**How:** `DELETE /quotation-queue/{requestId}/machines/{requestItemId}`. Only before its certificate was started (`409 machine_already_started` after); a standard job keeps at least one machine, unless it also sold a man day. Same people and window as step 8d."),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.DivideMachine))] = new(8.55, "Queue 8b2 · Divide a gear into certificates",
            """
            **When:** the inspector decides on site how many certificates a gear becomes (1000 slings: 7 certificates). **Who:** the inspector of the job, its coordinator, the technical manager, Admin, while the job is under way.
            **How:** `PUT /quotation-queue/{requestId}/machines/{requestItemId}/certificates` with `{ "certificates": [ { "quantity": 150, "serialNumbers": "CS-0001-CS-0150" }, ... ] }`. **As many certificates as he wants, no maximum.** Each has its own `quantity` (at least 1) and its own serial text: one free text, not interpreted or counted, at most **1000 characters** (`400` naming the certificate). The machine keeps the first one; every other becomes a new machine of the job. All share `divisionGroupId` and `divisionTotal` (the quantity before the first division); a sum that differs is accepted. Calling it again replaces the first division until a certificate of the gear is started.
            `409 not_a_gear`, `409 machine_already_started`. A gear certificate is one page: its serial text, its Description box and its free texts (defect, repairs, tests, note) share **1300 characters** (see `GET /certifications/serial-limits`), and saving the form over it answers `400`.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.Split))] = new(8.5, "Queue 8b · Divide a machine into several certificates",
            """
            **When:** a gear is inspected in numbers (for example 1000 slings with their serial numbers) and one certificate cannot list them all. **Who:** the assigned inspector, before the machine's certificate is started.
            **How:** `POST /quotation-queue/{requestId}/machines/{requestItemId}/split` with `serialNumbers` (one per entry, no commas, no repeats, at most 60 characters each and 5000 in all) and optionally `certificates`. Without it the fewest certificates that fit are made (a certificate prints at most 1000 characters of serial numbers; see `GET /certifications/serial-limits`). The serial numbers are shared out in order, nearly equal; the machine keeps the first share and each other share becomes a new machine of the job (same name, capacity...; `quantity` = its serial numbers, `serialNumber` = them joined by `, `). The answer is the new machine list. Then fill and submit each machine as usual.
            `400` when the serial numbers do not fit on the chosen number of certificates (the message says the fewest), `409 machine_already_started` once its certificate was saved, `409 not_divisible` for a machine without a serial number field.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.StartInspection))] = new(5, "Queue 5 · Inspector: start the inspection",
            """
            **When:** the inspector arrives and begins. **Who:** the assigned inspector (the technical manager and Admin can too).
            **How:** `POST /quotation-queue/{requestId}/start-inspection`, no body. It accepts the task if needed and moves the job to `in_progress`; calling it again is safe. The answer is the list of machines to inspect (same as queue 6).
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.ListMachines))] = new(6, "Queue 6 · List the machines of a job",
            """
            **How:** `GET /quotation-queue/{requestId}/machines`. One row per machine of the job: `requestItemId`, name, quantity, `templateKey`, the certificate `status` (`not_started`, `draft`, `submitted`, `returned`, `approved`, `delivered`), how many checklist rows are answered out of `checklistTotal`, the review note when it was returned, and the certificate number when approved. `progress` counts the machines submitted, approved and delivered. Everyone who can see the job can call it.
            **Buttons:** `canStartInspection` (show "Start inspection"), `canDeliver` (show "Deliver to client"), `canReview` (the job waits for the technical manager: show **reject**) and `canApprove` (it can be approved now: show **accept**) and, per machine, `canEdit` (inspector can fill it) already take the current user and the job's state into account, so the app does not have to work it out. When `canReview` is true and `canApprove` is false, **`reviewBlockers`** lists why (for example `Forklift Truck: the inspector has not filled in its certificate`): show it instead of the accept button; the job can still be sent back. `requestItemId` is the `id` of the item in `GET /requests/{requestId}`.
            **The review screen** needs no other call: every machine row also carries what is printed on its certificate (`type`, `templateName`, `manufacturer`, `capacity` (SWL), `model`, `inspectionStandards`, `examinationDate`, `nextExaminationDate`), the `result`, `pdfUrl` (the certificate as it will be printed, DRAFT until approved) and `qrUrl` (what its QR code opens); the job has `previewZipUrl` for all the certificates in one ZIP and `reviewHistory` for the earlier comments.
            **The coordinator's screen** needs no other call either: for everyone except the inspector the answer also has `request`, the whole request as in `GET /requests/{requestId}` (client, location, contact, items, the original email, history), next to the certificates.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.OpenMachine))] = new(7, "Queue 7 · Open one machine (the whole form in one call)",
            """
            **How:** `GET /quotation-queue/{requestId}/machines/{requestItemId}`. It returns everything the screen needs:
            - `header`: client, address, representative, the inspected item, the standard(s) and the last/next examination dates.
            - `fields`: the technical fields of this kind of machine ("Details of item under examination" on the certificate), already filled with the machine's own details where known (manufacturer, SWL, serial...). A field with a `unit` is a figure printed with that unit.
            - `testTypes`: the ticked "Test Type" boxes, and `testTypeOptions`: the boxes the certificate has.
            - `checklist`: sections and rows (`key` is `section.item`) with the saved answer, or empty when the machine has no checklist. `checklistValues` are `yes`, `no`, `na`.
            - `answers`, `texts`, `dates` (as `yyyy-MM-dd`): what was saved of the questionnaire; **`result`** is `satisfactory`, `unsatisfactory` or empty; `reviewNote` is the technical manager's comment and note after the job was sent back.
            - `canEdit`, `canReview` and `requestStatus` say what the current user can do now. **`readyToSubmit`** is true when nothing is missing, and **`missing`** lists what still stops a submit (for example `the examination date`, `12 checklist row(s)`), so the Submit button can be enabled and explained before it is pressed.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.SaveMachine))] = new(8, "Queue 8 · Inspector: save the machine (as often as needed)",
            """
            **How:** `PUT /quotation-queue/{requestId}/machines/{requestItemId}`. Send only what changed; everything is optional and merged with what was saved.
            - `fields`: `{ "ndt": "MT, no cracks" }` (keys from `fields` of queue 7).
            - `checklist`: `{ "tires_and_wheels.sidewalls_cracks": { "value": "no", "note": "Cut on the tyre" } }`. The value is `yes`, `no` or `na`; a `no` needs a note.
            - **`result`**: `satisfactory` or `unsatisfactory` (the checkbox at the end of the form). **Required before submitting**; Conclusion/Remarks on the certificate shows that one word only, Satisfactory or Unsatisfactory (the `conclusion` text is not printed). An unsatisfactory machine also needs `defectDescription`.
            - `answers`: `firstExamination`, `installedCorrectly`, `within6Months`, `within12Months`, `examinationScheme`, `exceptionalCircumstances`, `existingDanger`, `futureDanger`. **Two pairs are always opposite**: `firstExamination` / `installedCorrectly` and `within6Months` / `within12Months` (send one and the other is filled in as the opposite; both with the same value is `400`). A machine opens with **defaults**: Yes everywhere except `within12Months` (No), `firstExamination` (No, so `installedCorrectly` is Yes) and the two danger questions `existingDanger` / `futureDanger` (No: Yes would mean a defect exists). The form answer always carries all eight.
            - `testTypes`: the ticked "Test Type" boxes, for example `["visualFunction", "loadTest"]` (`visualFunction`, `loadTest`, `ndt`, `other`); more than one may be ticked, leave it out to keep them, `[]` unticks all. `texts.testType` is what "Other" says.
            - `texts`: `testType`, `conclusion`, `defectDescription`, `repairsRequired`, `testsCarriedOut`, `note` (printed as "Remarks / Ref. Report No."), `clientRepresentative`. `dates`: `examination`, `nextExamination`, `futureDangerBy`.
            Unknown keys answer `400`. Only while the job is `in_progress` (or returned); a submitted certificate is locked (`409`). The answer is the same form as queue 7, so the screen can refresh from it.
            Example (everything optional, dates are `yyyy-MM-dd`):
            ```json
            {
              "fields": { "ndt": "MT, no cracks", "loadTest": "110% of SWL" },
              "checklist": {
                "tires_and_wheels.tread_tread_mounting": { "value": "yes" },
                "tires_and_wheels.sidewalls_cracks": { "value": "no", "note": "Cut on the tyre" }
              },
              "answers": { "firstExamination": false, "within12Months": true, "examinationScheme": true, "exceptionalCircumstances": false, "existingDanger": false, "futureDanger": false },
              "result": "unsatisfactory",
              "texts": { "testType": "Visual", "defectDescription": "Cut tyre", "repairsRequired": "Replace the tyre" },
              "dates": { "examination": "2026-11-05", "nextExamination": "2027-11-05" }
            }
            ```
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.SubmitMachine))] = new(9, "Queue 9 · Inspector: submit the machine for review",
            """
            **How:** `POST /quotation-queue/{requestId}/machines/{requestItemId}/submit`, no body. If something is missing the answer is `409` with `code: certificate_incomplete` and a **`problems` array** with one entry per missing item (the result, dates, questionnaire, unanswered checklist rows, notes for `no`, the defect description for an unsatisfactory machine) that the app can show as a list. Blank texts get the usual wording (`NONE`, `N/A`).
            The first submit gives the certificate its **QR code** (kept from then on), so the previews in queues 10 and 10b show it. Every machine needs a certificate, Satisfactory or Unsatisfactory: when **every machine** of the job is submitted, the job moves to `certificate_submitted` and appears for the technical manager in `GET /quotation-queue/to-review`.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.SubmitAll))] = new(9.5, "Queue 9b · Inspector: submit all the certificates of the job",
            """
            **When:** every machine of the job has its certificate filled in and the inspector is ready to hand them over. **Who:** the assigned inspector (the technical manager and Admin too).
            **How:** `POST /quotation-queue/{requestId}/submit-all`, no body. **One call for the whole job, all or nothing**: each machine needs a saved, complete certificate. If any machine has none or an incomplete one, nothing is submitted and the answer is `409 certificate_incomplete` with `problems[]`, one entry per machine ("Chain Block: the certificate is not filled in", "Forklift: ... result ..."). Certificates already submitted are left alone. When all are submitted the job goes to the technical manager (`certificate_submitted`) and the answer is the machine list. Submitting one machine at a time (step 9) still works.
            Before submitting, look at each certificate with step 10 (`pdfUrl` of each machine: marked DRAFT, QR empty until approved) or all together with `GET /quotation-queue/{requestId}/certificates/preview.zip`.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.DownloadMachinePdf))] = new(10, "Queue 10 · Inspector and technical manager: see the certificate (PDF)",
            """
            **When:** any time after the machine was saved, to see exactly how the certificate will look. **Who:** the inspector of the job, the technical manager and Admin; the coordinator once the job is approved (`409` before).
            **How:** `GET /quotation-queue/{requestId}/machines/{requestItemId}/pdf`. Before approval it is marked **DRAFT**, carries the **QR code** from the first submit and shows `(on approval)` for the number; after approval it is the **stored final file**, byte for byte as issued.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.PreviewCertificatesZip))] = new(10.5, "Queue 10b · Technical manager: preview all the job's certificates (ZIP)",
            """
            **When:** before deciding, to look at every certificate of the job at once with its QR and everything. **Who:** the technical manager, Admin and the job's inspector; the coordinator gets `403` and uses queue 17 after approval.
            **How:** `GET /quotation-queue/{requestId}/certificates/preview.zip`. One PDF per machine that has been saved (`01-forklift-truck.pdf`, ...), exactly as it will be printed: marked **DRAFT** until approved, the stored final file after. Machines not saved yet are left out; `404` when none is saved.
            """),
        [Key<QuotationQueueController>(nameof(QuotationQueueController.ListToReview))] = new(11, "Queue 11 · Technical manager: the jobs to review",
            """
            **Who:** the technical manager or Admin. **How:** `GET /quotation-queue/to-review` (the same as `GET /quotation-queue?status=review`) lists the jobs whose machines are all submitted (request status `certificate_submitted`), with `certificates` counting the machines. Open one with queue 6 (`canReview` is true on the job and its machines) and the certificates with queue 10b.
            The other parts of `certify` work the same way: `status=returned` (the inspector's jobs sent back to fix), `status=approved` (the coordinator's jobs ready to hand over), `status=delivered`.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.ApproveAll))] = new(12, "Queue 12 · Technical manager: approve the job",
            """
            **When:** the job is `certificate_submitted` (every machine submitted) and the previews are right. The job is approved **as a whole**, never machine by machine, because its certificates go to the client together.
            **Who:** the technical manager or Admin. **How:** `POST /quotation-queue/{requestId}/approve-all`. The body is optional: `{ "signature": "[[0.1,0.2,0.3,0.4]]", "rememberSignature": true }` where `signature` is the hand-drawn signature as a JSON array of strokes (each stroke is x,y numbers between 0 and 1). Without a `signature` the one of the manager's profile is used (drawn or a picture, `PUT /auth/me/certificate-signature`), and without any the certificate carries the name only. The inspector's profile signature is printed under the inspector's name from the first submit; the manager's name and signature appear only on the approved certificate.
            Every certificate, **Satisfactory or Unsatisfactory**, gets its number (**`CERT-{year}-{0001...}`**, counting per team and year) and keeps the QR made on submit; the **final PDF is drawn once and filed under the client** (see the client's certificates in Configurations), and the machines' examination dates and result are written to their records. The job becomes `certificate_approved` and **goes to the coordinator** that owns it (`status=approved`), with the certificates and their QR codes (queues 15-18). A job that is not ready answers `409` with `code: job_not_ready` and a **`problems`** list, one line per machine that has no submitted certificate, and **nothing is changed**; a signature that is not an array of strokes (an image, for example) answers `400` with the expected format. The approval is **all or nothing**: it is saved in one transaction, so if anything fails no certificate is approved and no number is used up.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.ReturnToInspector))] = new(14, "Queue 14 · Technical manager: send the job back to the inspector",
            """
            **When:** something in the certificates must be fixed (a wrong value, a spelling mistake...). The whole job goes back.
            **How:** `POST /quotation-queue/{requestId}/return-to-inspector` with a general `note` (required) and optional comments on single machines:
            ```json
            { "note": "Please fix and resubmit",
              "machines": [ { "requestItemId": "...", "comment": "Serial number spelled wrong" } ] }
            ```
            Every submitted machine is reopened (a job that reached review with machines that were never submitted can be sent back too, so the inspector can finish them). Each shows its own comment and the note in `reviewNote` (queues 6 and 7), and every comment is kept in the job's **`reviewHistory`** (queue 6), newest first. The job becomes `certificate_returned` and shows for the inspector in `status=returned`; the inspector fixes the machines (queue 8) and submits them all again (queue 9), and the job is back in `to-review`.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.UpdateCertificateDetails))] = new(14.5, "Queue 14b · Coordinator: set each certificate's number and date before the handover",
            """
            **When:** the technical manager approved the job (`certificate_approved`, "ready to hand over") and the coordinator checks the certificates before sending them. **Who:** the coordinator that owns the request, the technical manager, Admin. Offer it when the job has `canEditCertificateDetails: true`.
            **How:** `PUT /quotation-queue/{requestId}/certificate-details` with `{ "certificates": [ { "requestItemId": "...", "certificateNumber": "CERT-2026-0100", "certificateDate": "2026-10-30" } ] }`. The machine list shows the current `certificateNumber` and `certificateDate` of each machine (the number is given at approval, the date is the approval day until it is changed). `certificateNumber`: at most 64 characters, unique in the team (`409 certificate_number_taken`); `certificateDate`: `yyyy-MM-dd`, from 2020 up to today. This is **the "Certificate No." and "Certificate Date" printed at the top of the certificate**: the inspector's examination dates are not touched. Each changed certificate is **drawn again** and the stored file replaced, so the PDF, the QR check page, the client's archive and the delivery email carry the new number and date. All or nothing; `409 not_approved` once the job was handed to the client.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.DownloadMachineQrCode))] = new(15, "Queue 15 · Download a certificate's QR code (PNG)",
            """
            **When:** the machine is approved. **How:** `GET /quotation-queue/{requestId}/machines/{requestItemId}/qr.png`. The same QR that is printed on the approved certificate, as an image to send to the client. Scanning it opens the **public check page** (no sign-in): it confirms the certificate is genuine (valid, or expired after its next examination date) and has a **Download certificate (PDF)** button that gives the certificate exactly as it was issued (`GET /verify/{code}/pdf`).
            The same QR stays with the certificate in the client's archive (`GET /clients/{clientId}/certificates`, field `qrUrl`, and `.../{id}/qr.png`), so it can be sent again at any time.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.PreviewDelivery))] = new(16, "Queue 16 · Coordinator: the Deliver button opens this email",
            """
            **When:** the job is `certificate_approved` (`status=approved`). **How:** `GET /quotation-queue/{requestId}/deliver-to-client/preview`. The email comes **ready to send**. `bodyHtml` is the email as the client sees it (the text, the coordinator's signature with the company logo, and the email being answered, quoted): show it in a web view; the coordinator edits `body` only, the signature is added when it goes out.
            - `to` (**the sender of the original request first**, then the client's certificates email), `cc`, `subject` (`Re: ...`, so it stays in the same thread) and `body`: a greeting, one block per certificate (machine, certificate number, **Satisfactory/Unsatisfactory**, examination dates and its check link) and the sign-off. `from` is the coordinator's mailbox.
            - `certificates[]`: every certificate that goes in it, with `pdfUrl` to **open it before sending**, `result`, dates and `verifyUrl`; `attachments` are the file names (one ZIP above about 18 MB).
            - `canSend` and `blockers[]`: whether the Send button works and why not (email switched off, no address, mailbox not set up, already delivered). `testEmailTo`: where the test copy goes. `alreadyDelivered`.
            - `warnings[]`: what is worth knowing and does not stop the delivery (the quotation of this man day was not sent yet).
            The coordinator may change `to`, `cc`, `subject` and `body` and send them back in queue 18.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.DownloadCertificatesZip))] = new(17, "Queue 17 · Coordinator: download all certificates and QR codes (ZIP)",
            "**How:** `GET /quotation-queue/{requestId}/certificates.zip` returns every certificate PDF of the job and, under `qr/`, the QR code of each one, for the coordinator, technical manager and Admin once the job is approved."),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.SendTestEmail))] = new(17.5, "Queue 17b · Coordinator: send a test copy to myself",
            """
            **When:** before Send, to see exactly what the client will get in a mail program. **How:** `POST /quotation-queue/{requestId}/deliver-to-client/test-email` with the same optional body as queue 18 (the coordinator's edits). The email goes **only to the signed-in user's own address**, with `[TEST]` in the subject, with every PDF attached. Nothing is recorded and the job does not change. Answers `409 email_disabled` while email delivery is off.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.DeliverToClient))] = new(18, "Queue 18 · Coordinator: Send to the client",
            """
            **When:** the job is `certificate_approved` (every machine approved), after the preview. **The Send button is one click: the app may wait a few seconds with an Undo before calling it.**
            **How:** `POST /quotation-queue/{requestId}/deliver-to-client`, optional body `{ "sentTo": "someone@client.com", "cc": ["boss@client.com"], "subject": "...", "message": "text of the email" }`. Each field replaces the suggestion of queue 16; leave it out to keep it. Wrong addresses answer `400` (nothing is sent), at most 10 `cc`.
            - **Email delivery on:** the email goes first (a reply to the original request, from the coordinator's mailbox, every PDF attached). Only when it was accepted are the certificates marked `delivered` and the job `sent_to_client`. If the mail server refuses, the answer is `502` and **nothing changes**, so Send can be pressed again (never two emails; the retry sends what was edited last). No address to send to: `409 no_recipient`.
            - **Email delivery off:** nothing is emailed and nothing fails; the certificates are just marked as handed over.
            The answer has `delivery: { emailSent, sentTo, cc, subject, sentAt, notice }`, and the same `delivery` stays on `GET .../machines` afterwards. **Who:** the owning coordinator, the technical manager or Admin.
            """),
        [Key<MachineInspectionController>(nameof(MachineInspectionController.DeliverManually))] = new(18.5, "Queue 18b · Coordinator: delivered another way (no email)",
            """
            **When:** the certificates were given on paper, by chat or picked up, or there is no address. **How:** `POST /quotation-queue/{requestId}/deliver-to-client/manual`, optional body `{ "deliveredTo": "Mr Hassan at reception", "note": "Printed and handed over" }`. The certificates become `delivered` and the job `sent_to_client` **without any email**, whatever the email setting; the note is kept in the job's history.
            """),
    };

    internal static string QueueDescription => "After acceptance: assign an inspector, inspect, review the certificates and deliver them to the client.";

    /// <summary>Admin-only client management, kept apart for testing.</summary>
    public const string TalabatTag = "talabat 3rfa";

    private static readonly Dictionary<string, Step> TalabatSteps = new()
    {
        [Key<AdminClientsController>(nameof(AdminClientsController.Create))] = new(1, "Admin 1 · Add a client",
            """
            **Who:** Admin only. **How:** `POST /admin/clients` with the client fields and the `contacts` (same body as setup 1) plus **`managerId`**, the technical manager whose team the client belongs to (required).
            """),
        [Key<AdminClientsController>(nameof(AdminClientsController.List))] = new(2, "Admin 2 · List the clients of every team",
            "**How:** `GET /admin/clients` returns the clients of all teams by name; `includeArchived=true` also returns archived ones."),
        [Key<AdminClientsController>(nameof(AdminClientsController.Get))] = new(3, "Admin 3 · Open a client",
            "**How:** `GET /admin/clients/{clientId}` returns the client with its contacts."),
        [Key<AdminClientsController>(nameof(AdminClientsController.Update))] = new(4, "Admin 4 · Change a client and its contacts",
            "**How:** `PUT /admin/clients/{clientId}` with the profile fields. Add `contacts` to change them: a contact with an `id` is edited, one without is added, one left out is removed. Leave `contacts` out to keep them."),
        [Key<AdminClientsController>(nameof(AdminClientsController.Delete))] = new(5, "Admin 5 · Delete or archive a client",
            """
            **How:** `DELETE /admin/clients/{clientId}`.
            - Default (`permanent=true`): the client and its contacts are **deleted for good**. Refused with `409 client_in_use` while requests or registered items still use the client; archive it instead.
            - `permanent=false`: the client is **archived**: it leaves the lists and can no longer be edited.
            """),
        [Key<DashboardController>(nameof(DashboardController.Overview))] = new(8, "Dashboard · The manager's overview",
            """
            **Who:** the technical manager (Admin may pass `managerId`). **How:** `GET /dashboard/overview` returns the whole overview screen in one call:
            - `pipeline`: the team's real requests by status (every status listed, as of today). The entry `request_received` is the **total of the requests that reached the offer stage or went on after it** (`quote_sent` up to `sent_to_client`, without `quote_rejected`); the other entries are the jobs in that status now.
            - `attention`: `equipmentOverdue`, `equipmentDueSoon` (next 30 days) and `jobsAwaitingReview` (`certificate_submitted`), with a `total`.
            - `certificates`: approved (issued) certificates `thisMonth`, `previousMonth` and `byMonth` (default the last 7 months) split into `safe`, `withConditions`, `notSafe`.
            - `equipmentDue`: the first 10 items overdue or due in 30 days, overdue first, with `total` and `overdue`.
            - `inspectorWorkload`: per active inspector in the period (default the last 30 days): `certificates` approved and `quotationsDone` (the jobs assigned to them that the technical manager approved in the period; a job counts when it is approved), most certificates first.
            Filters: `clientId`, `inspectorId` (not for equipment), and `from`+`to` (`yyyy-MM-dd`, both or neither, at most two years) for the workload and the chart. Months are counted in UTC.
            """),
    };

    /// <summary>Provisioning a new customer: its technical manager account and its company identity.</summary>
    public const string CompanyTag = "Create company";

    private static readonly Dictionary<string, Step> CompanySteps = new()
    {
        [Key<TechnicalManagersController>(nameof(TechnicalManagersController.Create))] = new(1, "Company 1 · Create a technical manager and its company",
            """
            **Who:** Admin only. **When:** a new company becomes a customer. Everything is set in one call.
            **How:** `POST /technical-managers` with `email`, `fullName`, `password` (at least 12 characters), `subscriptionMonths` (1 to 120, default 1) and `companyName` (at most 200 characters). The company name is required unless `companyProfile.name` is given (`companyName` wins when both are); without one the call answers `400 company_name_required` and creates nothing, because the company name is printed as the issuer of its certificates. Add `companyProfile` to set the company identity at the same time:
            - `name` and `address` go together: give both for the company's own details, or leave both out and the company is shown under its company name, with only the logo, accreditation marks and colours you send.
            - `phones`, `emails` (at most 5 each), `website`, `certificateTitle`, `issuerName`, `tagline`, `signerName`, `primaryColor` and `accentColor` (`#RRGGBB`).
            - `logoBase64` and `accreditationsBase64`: PNG, at most 1 MB and 4000 pixels a side each. Left out, the documents carry no logo or accreditation marks (a new company never gets another company's).
            A mistake in `companyProfile` answers `400` and creates no account. `409` when the email is already used.
            **Next:** sign in as the new manager and add the team (coordinators and inspectors), or open the profile (step 2).
            """),
        [Key<AdminCompanyProfilesController>(nameof(AdminCompanyProfilesController.Get))] = new(2, "Company 2 · Open the company profile of a team",
            "**How:** `GET /admin/managers/{managerId}/company-profile` returns the identity printed for that team, or `404` when it has none (the built-in profile is used)."),
        [Key<AdminCompanyProfilesController>(nameof(AdminCompanyProfilesController.Save))] = new(3, "Company 3 · Change the company profile of a team",
            """
            **Who:** Admin only. Do this when a new company is set up, before its first certificate or quotation: without a profile a new company's documents show only its company name. (Only companies that existed before 19 Nov 2026 keep the built-in identity of the first customer.)
            **How:** `PUT /admin/managers/{managerId}/company-profile` with `name` and `address` (together; leave both out to set only the images and colours under the company name), `certificateTitle`, `issuerName`, `tagline`, `phones`, `emails`, `website`, `signerName`, `primaryColor` and `accentColor` (`#RRGGBB`), and the images `logoBase64` and `accreditationsBase64` (PNG, at most 1 MB and 4000 pixels a side; left out keeps the current one, an empty text removes it; only a company that keeps the built-in identity gets the built-in ones when it has none). The same object can be sent as `companyProfile` in `POST /technical-managers`.
            It then shows on the certificates (header, logo, accreditation marks, section bars, footer, authorisation boxes), on the signature of the emails and on the quotation. A quotation of such a team has no cover and leaves out the pages of texts it does not have. Documents already issued do not change.
            """),
        [Key<TechnicalManagersController>(nameof(TechnicalManagersController.UpdateSubscription))] = new(4, "Company 4 · Activate, suspend or extend the subscription",
            "**Who:** Admin only. **How:** `PUT /technical-managers/{managerId}/subscription` with the new status and the end date of the subscription."),
    };

    internal static string CompanyDescription => "Admin: create a technical manager with its company, and manage its company profile and subscription.";

    internal static string TalabatDescription => "Admin shortcuts to manage the clients of any team, and the technical manager's overview dashboard.";

    /// <summary>The setup section: clients with their contacts and the items registered for each client.</summary>
    public const string ConfigTag = "Configurations";

    private static readonly Dictionary<string, Step> ConfigSteps = new()
    {
        [Key<ClientsController>(nameof(ClientsController.Create))] = new(1, "Setup 1 · Create a client",
            """
            **When:** a new customer is set up, before registering its items.
            **How:** send `name`, `isCompany`, `hasContract`, `location` (with optional `latitude`/`longitude`), `certificatesEmail` (where certificates are sent), `taxNumber`, `notes` and the `contacts` (name, email, phone, one `isPrimary`). **Who:** Technical managers and Admin only (a coordinator gets `403`). A manager creates the client for their own team; Admin sends `managerId` to choose the team.
            **Next:** register the client's items (setup 5). Clients are also created automatically when a request is saved with a new client name.
            """),
        [Key<ClientsController>(nameof(ClientsController.List))] = new(2, "Setup 2 · List clients",
            "**How:** `GET /clients` returns the clients of your team with their contacts, by name. `includeArchived=true` also returns archived ones."),
        [Key<ClientsController>(nameof(ClientsController.GetById))] = new(3, "Setup 3 · Open a client",
            "**How:** `GET /clients/{clientId}` returns the profile and the contacts. The inspection history is under the extras."),
        [Key<ClientsController>(nameof(ClientsController.Update))] = new(4, "Setup 4 · Update a client and its contacts",
            """
            **How:** `PUT /clients/{clientId}` with the profile fields. Add `contacts` to change them: a contact with an `id` of this client is kept and edited, one without an `id` is added, and one left out is removed. Leave `contacts` out to keep them as they are.
            """),
        [Key<EquipmentController>(nameof(EquipmentController.Create))] = new(5, "Setup 5 · Create an item for a client",
            """
            **When:** a client has equipment to be inspected. Every item belongs to one client, and the client must exist and not be archived. **Who:** Technical managers and Admin only.
            **How:** send `clientId`, `name` and, optionally, `itemType`, `category`, `manufacturer`, `model`, `serialNumber`, `capacity`, `locationInsideClientLocation`, `notes`, `labels`, `dates`, `checklist`, `attachments` and **`inspectionStandard`**, the standard the item is inspected against (for example `ASME B30.5`), and **`testType`**, how it is tested (for example `Visual & function test`; optional, printed on its certificates, and the inspector can change it there).
            **Note:** items are also registered automatically from the machines of a saved request. Select one in a request with its `equipmentId`.
            """),
        [Key<EquipmentController>(nameof(EquipmentController.List))] = new(6, "Setup 6 · List items",
            "**How:** `GET /equipment?clientId=...` returns the items of one client (or of all your clients without `clientId`). `includeArchived=true` also returns archived ones."),
        [Key<EquipmentController>(nameof(EquipmentController.GetById))] = new(7, "Setup 7 · Open an item",
            "**How:** `GET /equipment/{equipmentId}` returns the item with its `inspectionStandard`, dates and checklist."),
        [Key<EquipmentController>(nameof(EquipmentController.Update))] = new(8, "Setup 8 · Update an item",
            """
            **How:** `PUT /equipment/{equipmentId}` with the same body as the creation. `clientId` must stay the same: an item cannot move to another client. `inspectionStandard` and `testType` are kept when left out, changed when sent, and cleared when sent as an empty text.
            """),
        [Key<ClientCertificatesController>(nameof(ClientCertificatesController.List))] = new(19, "Extra · Certificates issued for a client",
            "**How:** `GET /clients/{clientId}/certificates` lists the certificates issued for the client, newest first (number, item, examination and next examination dates, SHA-256 of the PDF). A certificate is filed here when the technical manager approves it."),
        [Key<ClientCertificatesController>(nameof(ClientCertificatesController.DownloadPdf))] = new(19.5, "Extra · Download an issued certificate",
            "**How:** `GET /clients/{clientId}/certificates/{certificateFileId}/pdf` returns the PDF exactly as it was issued."),
        [Key<ClientCertificatesController>(nameof(ClientCertificatesController.DownloadQrCode))] = new(19.6, "Extra · Download an issued certificate's QR code",
            "**How:** `GET /clients/{clientId}/certificates/{certificateFileId}/qr.png` returns the certificate's QR code (the one printed on it) as an image to send to the client; it opens the public check page with the PDF download (`qrUrl` in the list)."),
        [Key<ClientsController>(nameof(ClientsController.GetHistory))] = new(20, "Extra · Client history",
            "**How:** `GET /clients/{clientId}/history` returns the client's previous requests with their certificates."),
        [Key<ClientsController>(nameof(ClientsController.Archive))] = new(21, "Extra · Delete a client",
            "**How:** `DELETE /clients/{clientId}` deletes the client and its contacts for good. Refused with `409 client_in_use` while requests or registered items still use the client."),
        [Key<EquipmentController>(nameof(EquipmentController.RecordInspection))] = new(22, "Extra · Record an inspection",
            "**How:** `POST /equipment/{equipmentId}/inspections` with `inspectedAt` and `nextDueAt`; sets the last inspection and the next due date."),
        [Key<EquipmentController>(nameof(EquipmentController.Archive))] = new(23, "Extra · Delete an item",
            "**How:** `DELETE /equipment/{equipmentId}` deletes the item for good. Refused with `409 equipment_in_use` while a request or an issued certificate still uses it."),
    };

    internal static string ConfigDescription => "One-time setup: clients with their contacts, and the items registered for each client.";

    /// <summary>Sections that are not part of the main workflow; they are listed last and say so.</summary>
    internal static readonly IReadOnlyDictionary<string, string> LegacyTags = new Dictionary<string, string>
    {
        ["QuotationDrafts"] = "**Legacy.** The older quotation-draft flow. It is not part of the main workflow: use **Requests & Quotations**."
    };

    internal static string Description => "From email to quotation: list requests, fill them in, price the quotation, send it, then accept, counter or reject.";

    private static string Key<TController>(string action) => $"{typeof(TController).Name}.{action}";

    internal static bool TryGetStep(OperationFilterContext context, out double order, out string title, out string guide, out string tag)
    {
        var type = context.MethodInfo.DeclaringType?.Name;
        var key = $"{type}.{context.MethodInfo.Name}";
        if (type is not null &&
            (Steps.TryGetValue(key, out var step) || QueueSteps.TryGetValue(key, out step) || ConfigSteps.TryGetValue(key, out step) || CompanySteps.TryGetValue(key, out step) || TalabatSteps.TryGetValue(key, out step)))
        {
            (order, title, guide) = (step.Order, step.Title, step.Guide);
            tag = Steps.ContainsKey(key) ? Tag : QueueSteps.ContainsKey(key) ? QueueTag : TalabatSteps.ContainsKey(key) ? TalabatTag : CompanySteps.ContainsKey(key) ? CompanyTag : ConfigTag;
            return true;
        }

        (order, title, guide, tag) = (0, string.Empty, string.Empty, string.Empty);
        return false;
    }

    internal static double? OrderOf(OpenApiOperation operation) =>
        operation.Extensions.TryGetValue(OrderExtension, out var value) && value is OpenApiDouble number ? number.Value : null;

    internal static void SetOrder(OpenApiOperation operation, double order) =>
        operation.Extensions[OrderExtension] = new OpenApiDouble(order);

    internal static string Format(double order) => order.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Moves the workflow endpoints into one tag and titles each with its step and how-to.</summary>
public sealed class WorkflowOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (!WorkflowDocs.TryGetStep(context, out var order, out var title, out var guide, out var tag)) return;

        var original = string.Join("\n\n", new[] { operation.Summary, operation.Description }
            .Where(text => !string.IsNullOrWhiteSpace(text)).Select(text => text!.Trim()));
        operation.Tags = [new OpenApiTag { Name = tag }];
        operation.Summary = title;
        operation.Description = string.IsNullOrEmpty(original)
            ? Dedent(guide)
            : $"{Dedent(guide)}\n\n---\n\n{original}";
        WorkflowDocs.SetOrder(operation, order);
    }

    // Keeps the line breaks of the guide so Swagger renders each "When / How / Next" on its own line.
    private static string Dedent(string guide) =>
        string.Join("\n\n", guide.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>Lists the workflow section first and in step order, and describes it.</summary>
public sealed class WorkflowDocumentFilter : IDocumentFilter
{
    public void Apply(OpenApiDocument swaggerDoc, DocumentFilterContext context)
    {
        // A path keeps all its methods together, so paths follow the first step they serve and methods follow their step.
        var ordered = new OpenApiPaths();
        foreach (var (path, item) in swaggerDoc.Paths
                     .OrderBy(entry => entry.Value.Operations.Values.Select(WorkflowDocs.OrderOf).Min() ?? double.MaxValue)
                     .ThenBy(entry => entry.Key, StringComparer.Ordinal))
        {
            var operations = item.Operations
                .OrderBy(entry => WorkflowDocs.OrderOf(entry.Value) ?? double.MaxValue)
                .ToList();
            item.Operations.Clear();
            foreach (var (type, operation) in operations)
            {
                item.Operations[type] = operation;
                operation.Extensions.Remove(WorkflowDocs.OrderExtension);
            }

            ordered.Add(path, item);
        }

        swaggerDoc.Paths = ordered;

        var names = swaggerDoc.Paths.Values.SelectMany(item => item.Operations.Values)
            .SelectMany(operation => operation.Tags.Select(tag => tag.Name))
            .Distinct()
            .OrderBy(name => name == WorkflowDocs.Tag ? 0
                : name == WorkflowDocs.QueueTag ? 1
                : name == WorkflowDocs.ConfigTag ? 2
                : name == WorkflowDocs.CompanyTag ? 3
                : name == WorkflowDocs.TalabatTag ? 4
                : WorkflowDocs.LegacyTags.ContainsKey(name) ? 6 : 5)
            .ThenBy(name => name, StringComparer.OrdinalIgnoreCase);
        var described = (swaggerDoc.Tags ?? [])
            .Where(tag => !string.IsNullOrWhiteSpace(tag.Description))
            .GroupBy(tag => tag.Name)
            .ToDictionary(group => group.Key, group => group.First().Description);
        swaggerDoc.Tags = names
            .Select(name => new OpenApiTag
            {
                Name = name,
                Description = name == WorkflowDocs.ConfigTag
                    ? WorkflowDocs.ConfigDescription
                    : name == WorkflowDocs.QueueTag
                    ? WorkflowDocs.QueueDescription
                    : name == WorkflowDocs.TalabatTag
                    ? WorkflowDocs.TalabatDescription
                    : name == WorkflowDocs.CompanyTag
                    ? WorkflowDocs.CompanyDescription
                    : name == WorkflowDocs.Tag
                    ? WorkflowDocs.Description
                    : WorkflowDocs.LegacyTags.GetValueOrDefault(name) ?? described.GetValueOrDefault(name)
            })
            .ToList();
    }
}
