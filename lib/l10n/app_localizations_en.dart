// ignore: unused_import
import 'package:intl/intl.dart' as intl;

import 'app_localizations.dart';

// ignore_for_file: type=lint

/// The translations for English (`en`).
class AppLocalizationsEn extends AppLocalizations {
  AppLocalizationsEn([String locale = 'en']) : super(locale);

  @override
  String get showPassword => 'Show password';

  @override
  String get hidePassword => 'Hide password';

  @override
  String get back => 'Back';

  @override
  String get cancel => 'Cancel';

  @override
  String get splashStart => 'Get started';

  @override
  String get splashWelcome => 'Welcome to';

  @override
  String get splashHint =>
      'Digital inspections, certificates and requests — all in one place.';

  @override
  String get loginHeroEyebrow => 'INSPECTION MANAGEMENT';

  @override
  String get loginHeroLine1 => 'Inspect smarter.';

  @override
  String get loginHeroLine2 => 'Certify faster.';

  @override
  String get signInTitle => 'Welcome back';

  @override
  String get signInSubtitle =>
      'Sign in to see your requests, tasks and certificates.';

  @override
  String get workEmail => 'Work email';

  @override
  String get emailHint => 'name@company.com';

  @override
  String get password => 'Password';

  @override
  String get keepMeSignedIn => 'Keep me signed in';

  @override
  String get forgotPassword => 'Forgot password?';

  @override
  String get signIn => 'Sign in';

  @override
  String get signInRoleHint =>
      'You\'ll go straight to your own screens — coordinator, inspector or technical manager.';

  @override
  String get noAccount => 'No account? Ask your admin to add you.';

  @override
  String get resetTitle => 'Reset your password';

  @override
  String get resetSubtitle =>
      'Enter your work email and we\'ll send you a link to set a new password.';

  @override
  String get sendResetLink => 'Send reset link';

  @override
  String get resendResetLink => 'Send again';

  @override
  String get checkInboxTitle => 'Check your inbox';

  @override
  String get checkInboxMessage =>
      'If this email has an account, a reset link is on its way. It expires in 1 hour.';

  @override
  String get rememberedIt => 'Remembered it?';

  @override
  String get backToSignIn => 'Back to sign in';

  @override
  String get errorEmailRequired => 'Enter your work email.';

  @override
  String get errorEmailInvalid => 'Enter a valid email address.';

  @override
  String get errorPasswordRequired => 'Enter your password.';

  @override
  String get errorInvalidCredentials => 'Email or password is incorrect.';

  @override
  String get errorAccountDisabled =>
      'This account is deactivated. Contact your admin.';

  @override
  String get errorNoProfile =>
      'Your account isn\'t set up yet. Ask your admin to give you a role.';

  @override
  String get errorTooManyAttempts =>
      'Too many failed attempts. Wait a few minutes and try again.';

  @override
  String get errorSubscriptionInactive =>
      'Your company\'s subscription has ended. Ask your admin to renew it.';

  @override
  String get errorNetwork =>
      'No connection. Check your internet and try again.';

  @override
  String get errorUnavailable =>
      'Sign-in isn\'t available right now. Try again later.';

  @override
  String get errorUnknown => 'Something went wrong. Try again.';

  @override
  String get profile => 'Profile';

  @override
  String get email => 'Email';

  @override
  String get phone => 'Phone';

  @override
  String get qualifications => 'Qualifications';

  @override
  String get notSet => 'Not set';

  @override
  String get signOut => 'Sign out';

  @override
  String get signOutConfirmTitle => 'Sign out?';

  @override
  String get signOutConfirmMessage =>
      'You\'ll need your email and password to sign in again.';

  @override
  String get profileThisMonth => 'This month';

  @override
  String get profileStatQuotesSent => 'Quotes sent';

  @override
  String get profileStatAccepted => 'Accepted';

  @override
  String get profileStatClients => 'Clients';

  @override
  String get profileStatJobsAssigned => 'Jobs assigned';

  @override
  String get profileStatReassigned => 'Reassigned';

  @override
  String get profileStatInspectors => 'Inspectors';

  @override
  String get profileStatInspections => 'Inspections';

  @override
  String get profileStatCertificates => 'Certificates';

  @override
  String get profileStatReturned => 'Returned';

  @override
  String get profileStatReviewed => 'Reviewed';

  @override
  String get profileStatSent => 'Sent';

  @override
  String get editAction => 'Edit';

  @override
  String get changePhotoAction => 'Change photo';

  @override
  String get viewAction => 'View';

  @override
  String get myWorkTitle => 'My work';

  @override
  String get qualifiedForLabel => 'Qualified for';

  @override
  String get availableForTasksLabel => 'Available for new tasks';

  @override
  String get requestLeaveAction => 'Request leave';

  @override
  String get mySignatureTitle => 'My signature';

  @override
  String get updateAction => 'Update';

  @override
  String get addSignatureAction => 'Add';

  @override
  String get signatureOnFileLabel => 'Signature on file';

  @override
  String get noSignatureLabel => 'No signature added yet';

  @override
  String get accountSectionTitle => 'Account';

  @override
  String get personalInfoLabel => 'Personal info';

  @override
  String get changePasswordLabel => 'Change password';

  @override
  String get languageLabel => 'Language';

  @override
  String get helpGuidesLabel => 'Help & guides';

  @override
  String get contactAdminLabel => 'Contact admin';

  @override
  String versionLabel(String version) {
    return 'Version $version';
  }

  @override
  String get roleCoordinator => 'Coordinator';

  @override
  String get roleInspector => 'Inspector';

  @override
  String get roleTechnicalManager => 'Technical manager';

  @override
  String get roleAdmin => 'Admin';

  @override
  String get homeCoordinator => 'Ready to assign';

  @override
  String get homeInspector => 'My tasks';

  @override
  String get homeTechnicalManager => 'Review queue';

  @override
  String get homeAdmin => 'Users';

  @override
  String homeGreeting(String name) {
    return 'Hello, $name';
  }

  @override
  String get homeComingSoon =>
      'You\'re signed in and on the right screen. This list is built in a later feature.';

  @override
  String get roleFinance => 'Finance';

  @override
  String get roleManagingDirector => 'Managing director';

  @override
  String get roleMerchandiser => 'Merchandiser';

  @override
  String get homeWms => 'WMS modules';

  @override
  String get wmsModuleInventory => 'Inventory';

  @override
  String get wmsModuleReceiving => 'Receiving';

  @override
  String get wmsModulePicking => 'Picking';

  @override
  String get wmsModuleShipping => 'Shipping';

  @override
  String get justNow => 'Just now';

  @override
  String minutesAgo(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count m ago',
      one: '1 m ago',
    );
    return '$_temp0';
  }

  @override
  String hoursAgo(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count h ago',
      one: '1 h ago',
    );
    return '$_temp0';
  }

  @override
  String daysAgo(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count d ago',
      one: '1 d ago',
    );
    return '$_temp0';
  }

  @override
  String get statusRequestReceived => 'New';

  @override
  String get statusQuoteDraft => 'Draft';

  @override
  String get statusQuoteSent => 'Sent';

  @override
  String get statusCounterOfferSent => 'Counter offer sent';

  @override
  String get statusClientCountered => 'Countered';

  @override
  String get statusQuoteRejected => 'Rejected';

  @override
  String get statusClientDeclined => 'Declined';

  @override
  String get statusQuoteAccepted => 'Accepted';

  @override
  String get statusAssigned => 'Assigned';

  @override
  String get statusTaskAccepted => 'Task accepted';

  @override
  String get statusInProgress => 'In progress';

  @override
  String get statusCertificateSubmitted => 'Certificate submitted';

  @override
  String get statusCertificateReturned => 'Returned';

  @override
  String get statusCertificateApproved => 'Approved';

  @override
  String get statusSentToClient => 'Sent to client';

  @override
  String get waitingOver24h => 'Waiting 24h+';

  @override
  String get requestsGreetingMorning => 'Good morning';

  @override
  String get requestsGreetingAfternoon => 'Good afternoon';

  @override
  String get requestsGreetingEvening => 'Good evening';

  @override
  String requestsGreetingNameRole(String name, String role) {
    return '$name · $role';
  }

  @override
  String get notifications => 'Notifications';

  @override
  String get navRequests => 'Requests';

  @override
  String get navQuotations => 'Quotations';

  @override
  String get searchRequestsHint => 'Search client, equipment or ID';

  @override
  String get tabNew => 'New';

  @override
  String tabCount(String label, int count) {
    return '$label · $count';
  }

  @override
  String get needsYourReply => 'Needs your reply';

  @override
  String get newestFirst => 'Newest first';

  @override
  String get reviewAndQuote => 'Review & quote';

  @override
  String get continueQuote => 'Continue quote';

  @override
  String get newClientTag => 'New client';

  @override
  String unitsCount(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count units',
      one: '1 unit',
    );
    return '$_temp0';
  }

  @override
  String get emptyNewRequests => 'No new requests. Nice and clear.';

  @override
  String get tabMaybe => 'Maybe';

  @override
  String get maybeRequestsHeading => 'From unknown senders';

  @override
  String get emptyMaybeRequests => 'No emails from unknown senders.';

  @override
  String get confirmRequest => 'Confirm as request';

  @override
  String get confirmRequestError =>
      'Couldn\'t confirm the request. Please try again.';

  @override
  String get clientRequiredTitle => 'Sender isn\'t registered';

  @override
  String clientRequiredMessage(String sender) {
    return '$sender isn\'t registered under any client yet. Add the sender to a client and this email becomes its request by itself.';
  }

  @override
  String get addSenderToClientAction => 'Add to a client';

  @override
  String get chooseClientTitle => 'Choose a client';

  @override
  String get chooseClientSearchHint => 'Search clients';

  @override
  String get noClientsFound => 'No clients found.';

  @override
  String get clientPickHint => 'Tap to choose the client';

  @override
  String get clientEmailsTitle => 'Client emails';

  @override
  String get clientEmailsIntro =>
      'Emails from these addresses or domains become this client\'s requests. The emails of the client\'s contacts and its certificates email count automatically.';

  @override
  String get clientEmailsEmpty => 'No addresses registered yet.';

  @override
  String get clientEmailAddHint => 'buyer@company.com or company.com';

  @override
  String get clientEmailAddAction => 'Add';

  @override
  String get clientEmailDomainLabel => 'Domain';

  @override
  String get clientEmailThisAddress => 'This address';

  @override
  String clientEmailWholeDomain(String domain) {
    return 'Whole domain ($domain)';
  }

  @override
  String get clientEmailAdded => 'Sender added.';

  @override
  String clientEmailPromotedMessage(int count) {
    return 'Sender added. Waiting emails that became requests: $count';
  }

  @override
  String get clientsErrorInvalidPattern =>
      'Enter a valid email address or domain.';

  @override
  String get clientsErrorNotFound => 'This client wasn\'t found.';

  @override
  String get clientsErrorDuplicate =>
      'This address or domain is already registered.';

  @override
  String get fromEmailSuggestionsTitle => 'From the email';

  @override
  String get fromEmailSuggestionsSubtitle =>
      'Machines of this client the email seems to ask about.';

  @override
  String get suggestionAddAction => 'Add';

  @override
  String get suggestionAdded => 'Added to the request.';

  @override
  String get suggestionLevelHigh => 'Clear match';

  @override
  String get suggestionLevelMedium => 'Possible match';

  @override
  String get suggestionLevelAmbiguous => 'Several fit';

  @override
  String get suggestionReasonSerial => 'by serial number';

  @override
  String get suggestionReasonName => 'by name';

  @override
  String get suggestionReasonModel => 'by model';

  @override
  String get fillFromEmailAction => 'Fill from email';

  @override
  String get fillFromEmailDone => 'Request filled from the email.';

  @override
  String get fillFromEmailNothing =>
      'Nothing clear to add was found in the email.';

  @override
  String get invalidMachineError =>
      'A selected machine doesn\'t belong to this client (or no longer exists). Choose the client\'s machines and try again.';

  @override
  String get chooseMachineAction => 'Choose a machine';

  @override
  String get changeMachineAction => 'Change';

  @override
  String get machinePickerTitle => 'Client\'s machines';

  @override
  String get searchMachinesHint => 'Search machines';

  @override
  String get noMachinesForClient =>
      'This client has no machines registered yet.';

  @override
  String get clientMachineLinked => 'Linked to the client\'s machine';

  @override
  String get deleteRequest => 'Delete';

  @override
  String get deleteRequestTitle => 'Delete this email?';

  @override
  String get deleteRequestMessage =>
      'It will be removed from your inbox and cannot be restored.';

  @override
  String get deleteRequestError =>
      'Couldn\'t delete the request. Please try again.';

  @override
  String emptySearch(String query) {
    return 'Nothing matches \"$query\".';
  }

  @override
  String get requestsLoadError => 'Couldn\'t load the requests inbox.';

  @override
  String get requestsConflict =>
      'This request was changed by someone else. Pull down to refresh the inbox, then open it again.';

  @override
  String get requestsPermissionDenied =>
      'You don\'t have permission to view the requests inbox.';

  @override
  String get retry => 'Retry';

  @override
  String get requestDetailTitle => 'Request';

  @override
  String get stepRequest => 'Request';

  @override
  String get stepQuote => 'Quote';

  @override
  String get stepAssign => 'Assign';

  @override
  String get stepInspect => 'Inspect';

  @override
  String get stepCertify => 'Certify';

  @override
  String get stepSent => 'Sent';

  @override
  String get clientLabel => 'Client';

  @override
  String get locationLabel => 'Location';

  @override
  String get clientLocationLabel => 'Client location';

  @override
  String get equipmentLocationLabel => 'Equipment location';

  @override
  String equipmentItemOf(int number, int total) {
    return 'Item $number of $total';
  }

  @override
  String get prNumberLabel => 'PR number';

  @override
  String get preferredDateLabel => 'Preferred date';

  @override
  String get accessNotesLabel => 'Access notes';

  @override
  String get equipmentLabel => 'Equipment';

  @override
  String get capacityLabel => 'Capacity';

  @override
  String get quantityLabel => 'Quantity';

  @override
  String get readFullEmail => 'Read full email';

  @override
  String get showLessEmail => 'Show less';

  @override
  String get notReadyToQuote =>
      'Add the client, at least one equipment item and the location before quoting.';

  @override
  String get completeRequestAction => 'Complete request';

  @override
  String get completeRequestSheetTitle => 'Complete this request';

  @override
  String get completeRequestSheetSubtitle =>
      'Add the client, location and equipment this request needs before it can be quoted.';

  @override
  String get clientNameLabel => 'Client name';

  @override
  String get errorClientNameRequired => 'Enter the client\'s name.';

  @override
  String get addEquipmentItemAction => '+ Add equipment';

  @override
  String get removeItemAction => 'Remove';

  @override
  String get equipmentTypeLabel => 'Equipment type';

  @override
  String get saveAction => 'Save';

  @override
  String get errorEquipmentTypeRequired => 'Enter the equipment type.';

  @override
  String get errorEquipmentRequired => 'Add at least one equipment item.';

  @override
  String get requestCompleted => 'Request completed.';

  @override
  String get chooseClientAction => 'Choose client';

  @override
  String get clientMatchedBadge => 'Matched';

  @override
  String get clientRequiredBadge => 'Required';

  @override
  String get intakeClientHint => 'Choose the client this request is for.';

  @override
  String get locationHint => 'Where the inspection takes place';

  @override
  String get accessNotesHint => 'Gate, site contact, safety gear…';

  @override
  String get equipmentTypeHint => 'e.g. Overhead crane';

  @override
  String get intakeEquipmentEmptyTitle => 'No equipment yet';

  @override
  String get intakeEquipmentEmptyBody =>
      'Fill it from the email, or pick the client\'s machines yourself.';

  @override
  String get chooseFromMachinesAction => 'Choose from client\'s machines';

  @override
  String get addManuallyAction => 'Add manually';

  @override
  String get machineNotLinked => 'Not linked to a registered machine';

  @override
  String get decreaseQuantityAction => 'Decrease quantity';

  @override
  String get increaseQuantityAction => 'Increase quantity';

  @override
  String get saveDetailsAction => 'Save details';

  @override
  String get saveAndOpenQuotationAction => 'Save & open quotation';

  @override
  String get openQuotationAction => 'Open quotation';

  @override
  String get requestDetailsSaved =>
      'Details saved. You can quote this request now.';

  @override
  String get editDetailsAction => 'Edit details';

  @override
  String get hideDetailsAction => 'Hide details';

  @override
  String get requestDetailsTitle => 'Details';

  @override
  String get clientMachinesAction => 'Client\'s machines';

  @override
  String machinesCount(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count machines',
      one: '1 machine',
    );
    return '$_temp0';
  }

  @override
  String machineSerialLine(String serial) {
    return 'Serial $serial';
  }

  @override
  String get copyIdAction => 'Copy ID';

  @override
  String itemsCount(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count items',
      one: '1 item',
    );
    return '$_temp0';
  }

  @override
  String get siteLocationLabel => 'Site location';

  @override
  String get intakeReadyTitle => 'Ready to quote';

  @override
  String intakeProgressTitle(int done, int total) {
    return '$done of $total ready. Fill in the rest to quote.';
  }

  @override
  String partNeeded(String label) {
    return '$label needed';
  }

  @override
  String get intakeReadyHint => 'All set — save the details to start quoting.';

  @override
  String requestMovedOnMessage(String status) {
    return 'A quote already exists for this request — current status: $status. Manage it from Quotations.';
  }

  @override
  String requestRejectedReasonMessage(String reason) {
    return 'You rejected this request: $reason';
  }

  @override
  String get viewInQuotationsAction => 'View in Quotations';

  @override
  String get comingSoon => 'This isn\'t built yet.';

  @override
  String get howDoYouWantToReply => 'How do you want to reply?';

  @override
  String get yourResponse => 'Your response';

  @override
  String get replyOfferShort => 'Send offer';

  @override
  String get replyAccept => 'Accept';

  @override
  String get replyAcceptSubtitle => 'Use your standard rate';

  @override
  String get replyOffer => 'Send price offer';

  @override
  String get replyOfferSubtitle => 'Set a price for this request';

  @override
  String get replyReject => 'Reject';

  @override
  String get replyRejectSubtitle => 'Tell the client why';

  @override
  String get chooseReplyTypeFirst => 'Choose how you want to reply first.';

  @override
  String get pricePerUnit => 'Price per unit';

  @override
  String get validFor => 'Valid for';

  @override
  String get currencyLabel => 'Currency';

  @override
  String validityDaysOption(int days) {
    return '$days days';
  }

  @override
  String get messageToClient => 'Message to client';

  @override
  String get optionalLabel => 'optional';

  @override
  String get reasonToClient => 'Reason for rejecting';

  @override
  String totalForUnits(String units) {
    return 'Total for $units';
  }

  @override
  String get standardRateApplies => 'Uses your standard rate';

  @override
  String get saveDraft => 'Save draft';

  @override
  String get sendQuotation => 'Send quotation';

  @override
  String get acceptQuotation => 'Accept quotation';

  @override
  String get errorPriceRequired => 'Enter a price per unit.';

  @override
  String get errorScopeRequired =>
      'Add at least one point to the scope of work.';

  @override
  String get errorReasonRequired => 'Tell the client why you\'re rejecting.';

  @override
  String get actionPermissionDenied => 'You don\'t have permission to do that.';

  @override
  String get actionFailed => 'Something went wrong. Try again.';

  @override
  String get draftSaved => 'Draft saved.';

  @override
  String quotationSent(int version) {
    return 'Quotation sent (v$version).';
  }

  @override
  String get requestRejected => 'Request rejected.';

  @override
  String get quotationsTitle => 'Quotations';

  @override
  String get filter => 'Filter';

  @override
  String get quotationsEmpty => 'No quotations yet.';

  @override
  String quoteVersionLabel(int version) {
    return 'v$version';
  }

  @override
  String get quoteDraftLabel => 'Draft';

  @override
  String get quotationExpiredLabel => 'Expired';

  @override
  String get quotationSupersededLabel => 'Superseded';

  @override
  String get requestNoLongerAvailable => 'This request is no longer available.';

  @override
  String quoteNumberVersion(String quoteNumber, String version) {
    return '$quoteNumber · $version';
  }

  @override
  String get tabOpen => 'Open';

  @override
  String get tabAccepted => 'Accepted';

  @override
  String get tabRejected => 'Rejected';

  @override
  String get tileAwaitingClient => 'Awaiting client';

  @override
  String get tileClientReplied => 'Client replied';

  @override
  String get tileExpiringSoon => 'Expiring soon';

  @override
  String get tileAcceptedThisMonth => 'Accepted this month';

  @override
  String get openValueLabel => 'Open value';

  @override
  String get sortOldestFirstLabel => 'Oldest first';

  @override
  String sentAgo(String time) {
    return 'Sent $time';
  }

  @override
  String repliedAgo(String time) {
    return 'Replied $time';
  }

  @override
  String expiresIn(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: 'Expires in $count days',
      one: 'Expires in 1 day',
      zero: 'Expires today',
    );
    return '$_temp0';
  }

  @override
  String expiredLabel(String time) {
    return 'Expired $time';
  }

  @override
  String get quoteBadgeCounterOffer => 'Counter-offer';

  @override
  String get quoteBadgeQuestion => 'Question';

  @override
  String get yourPriceLabel => 'Your price';

  @override
  String get clientAsksLabel => 'Client asks';

  @override
  String get actionSendReminder => 'Send reminder';

  @override
  String get actionRespond => 'Respond';

  @override
  String get actionExtendOrResend => 'Extend or resend';

  @override
  String get actionViewJob => 'View job';

  @override
  String get actionRequote => 'Re-quote';

  @override
  String get actionContinueDraft => 'Continue';

  @override
  String quoteMissingPrices(int count) {
    return 'Missing prices: $count';
  }

  @override
  String get reminderSent => 'Reminder logged.';

  @override
  String get boardEmptyOpen => 'Nothing awaiting a client right now.';

  @override
  String get boardEmptyAccepted => 'Nothing accepted yet.';

  @override
  String get boardEmptyRejected => 'Nothing rejected — good sign.';

  @override
  String boardEmptySearch(String query) {
    return 'Nothing matches \"$query\".';
  }

  @override
  String get searchQuotesHint => 'Search client, request ID or quote number';

  @override
  String get quoteDetailTitle => 'Quote history';

  @override
  String timelineSent(int version) {
    return 'Quote v$version sent';
  }

  @override
  String get timelineDraft => 'Draft';

  @override
  String timelineClientCountered(String price) {
    return 'Client countered $price';
  }

  @override
  String get timelineClientAccepted => 'Client accepted';

  @override
  String get timelineClientDeclined => 'Client declined';

  @override
  String get timelineRejectedByYou => 'You rejected the request';

  @override
  String get timelineSupersededLabel => 'Superseded';

  @override
  String get logClientReplyTitle => 'Log the client\'s reply';

  @override
  String get outcomeCounter => 'Countered';

  @override
  String get outcomeCounterSubtitle => 'They proposed a different price';

  @override
  String get outcomeAccepted => 'Accepted';

  @override
  String get outcomeAcceptedSubtitle => 'They agreed to this version';

  @override
  String get outcomeDeclined => 'Declined';

  @override
  String get outcomeDeclinedSubtitle => 'They\'re not moving forward';

  @override
  String get clientPriceLabel => 'Their price per unit';

  @override
  String get noteLabel => 'Note';

  @override
  String get noteOptionalLabel => 'Note (optional)';

  @override
  String get logReply => 'Log reply';

  @override
  String get replyLogged => 'Reply logged.';

  @override
  String get sendNewVersion => 'Send new version';

  @override
  String acceptedVersionLabel(String version) {
    return 'Accepted: $version';
  }

  @override
  String get readOnlyAcceptedNotice =>
      'This quote was accepted. The price is locked.';

  @override
  String get errorClientPriceRequired => 'Enter the client\'s price.';

  @override
  String get negotiationHistoryTitle => 'Negotiation history';

  @override
  String get timelineRequestReceived => 'Request received';

  @override
  String get timelineViaEmail => 'email';

  @override
  String get timelineViaManual => 'manual entry';

  @override
  String timelineReceivedVia(String date, String source) {
    return '$date · by $source';
  }

  @override
  String timelineSentByYouMeta(String date) {
    return '$date · by you';
  }

  @override
  String timelineValidDays(int days) {
    return 'valid $days days';
  }

  @override
  String get timelineYourResponseTitle => 'Your response';

  @override
  String get timelineChooseOption => 'Choose an option below';

  @override
  String get requestLabel => 'Request';

  @override
  String get statusLabel => 'Status';

  @override
  String validUntilLabel(String version) {
    return '$version valid until';
  }

  @override
  String get yourTurnBadge => 'Your turn';

  @override
  String sendNewPriceVersion(String version) {
    return 'Send new price ($version)';
  }

  @override
  String get acceptClientPrice => 'Accept client\'s price';

  @override
  String get logOtherReply => 'Log other reply';

  @override
  String get markDeclined => 'Mark declined';

  @override
  String get acceptDisclaimer =>
      'Accepting sends the job to the coordinator and locks the price.';

  @override
  String get respondToClientTitle => 'Respond to client';

  @override
  String get clientRepliesTitle => 'Client replies';

  @override
  String get clientRepliedBadge => 'Client replied';

  @override
  String get clientRepliesHint =>
      'Their email, without the quoted messages and signature.';

  @override
  String replyFromLine(String name, String time) {
    return '$name · $time';
  }

  @override
  String get reopenQuotation => 'Reopen to edit';

  @override
  String get reopenQuotationHint =>
      'Opens a new revision with the same prices, for changes after a call or a reply.';

  @override
  String get quotationReopened => 'Reopened for editing.';

  @override
  String get dismissReply => 'Ignore reply';

  @override
  String get dismissReplyHint =>
      'Not important: go back to waiting for the client.';

  @override
  String get replyDismissed => 'Reply ignored.';

  @override
  String get acceptOfferAction => 'Accept the offer';

  @override
  String get rejectRequestAction => 'Reject the request';

  @override
  String get rejectRequestTitle => 'Reject this request?';

  @override
  String get quotationAcceptedMessage => 'Quotation accepted.';

  @override
  String get quotationConflictMessage =>
      'The request is no longer in a state where this can be done. Reload and try again.';

  @override
  String get errorLocationRequired => 'Enter the location.';

  @override
  String get navQueue => 'Queue';

  @override
  String get navMore => 'More';

  @override
  String get statUnassigned => 'Unassigned';

  @override
  String get statScheduled => 'Scheduled';

  @override
  String get statInProgress => 'In progress';

  @override
  String get coordinatorQueueHeading => 'Accepted quotations';

  @override
  String get byDueDate => 'By due date';

  @override
  String get emptyCoordinatorQueue =>
      'Nothing to assign or schedule right now.';

  @override
  String get emptyCoordinatorQueueFiltered =>
      'No jobs in this group right now.';

  @override
  String get assignInspectorAction => 'Assign inspector';

  @override
  String get dueToday => 'Due today';

  @override
  String get dueTomorrow => 'Due tomorrow';

  @override
  String dueInDays(int days) {
    return 'Due in $days days';
  }

  @override
  String overdueByDays(int days) {
    return 'Overdue by $days days';
  }

  @override
  String get assignInspectorTitle => 'Assign inspector';

  @override
  String get pickTimeStepLabel => '1. Pick a time';

  @override
  String get dateLabel => 'Date';

  @override
  String get startTimeLabel => 'Start';

  @override
  String get chooseInspectorStepLabel => '2. Choose inspector';

  @override
  String get assignNotesLabel => '3. Notes (optional)';

  @override
  String get pickTimeTitle => 'Pick a time';

  @override
  String get chooseInspectorTitle => 'Choose inspector';

  @override
  String get assignNotesTitle => 'Notes';

  @override
  String get optionalChipLabel => 'Optional';

  @override
  String get assignNotesHint => 'Add a note for the inspector';

  @override
  String get idCopiedMessage => 'ID copied.';

  @override
  String get noQualificationsListed => 'No qualifications on file';

  @override
  String get bestMatchTag => 'Best match';

  @override
  String get emptyInspectors => 'No active inspectors yet.';

  @override
  String get errorInspectorRequired => 'Choose an inspector.';

  @override
  String assignAndNotifyAction(String name) {
    return 'Assign & notify $name';
  }

  @override
  String get assignmentSuccessMessage => 'Inspector assigned.';

  @override
  String get filterAll => 'All';

  @override
  String onLeaveUntilLabel(String date) {
    return 'On leave until $date';
  }

  @override
  String get taskAcceptedBadge => 'Accepted';

  @override
  String get navTasks => 'Tasks';

  @override
  String get navCertificates => 'Certificates';

  @override
  String get navTimesheet => 'Timesheet';

  @override
  String get newTaskLabel => 'New task';

  @override
  String get fromYourCoordinatorLabel => 'from your coordinator';

  @override
  String get openAction => 'Open';

  @override
  String get needsResponseBadge => 'Needs response';

  @override
  String get taskInProgressBadge => 'In progress';

  @override
  String get continueCertificateAction => 'Continue certificate';

  @override
  String get acceptAction => 'Accept';

  @override
  String get declineAction => 'Decline';

  @override
  String get declineTaskTitle => 'Decline this task?';

  @override
  String get declineReasonHint => 'Reason (optional)';

  @override
  String get taskAcceptedMessage => 'Task accepted.';

  @override
  String get taskDeclinedMessage => 'Task declined.';

  @override
  String get tasksFilterToday => 'Today';

  @override
  String get tasksFilterUpcoming => 'Upcoming';

  @override
  String get tasksFilterOverdue => 'Overdue';

  @override
  String get tomorrowLabel => 'Tomorrow';

  @override
  String get todayLabel => 'Today';

  @override
  String get directionsAction => 'Directions';

  @override
  String get certificatesLabel => 'Certificates';

  @override
  String get checklistLabel => 'Checklist';

  @override
  String get machineAvailableAfterStart =>
      'Available after you start the inspection';

  @override
  String get startInspectionHint =>
      'Notifies the coordinator that you\'re on site';

  @override
  String machineSerialTag(String serial) {
    return 'S/N $serial';
  }

  @override
  String machineQtyTag(int count) {
    return 'Qty $count';
  }

  @override
  String get emptyTasksToday => 'Nothing scheduled for today.';

  @override
  String get emptyTasksUpcoming => 'No upcoming tasks.';

  @override
  String get emptyTasksOverdue => 'No overdue tasks. You are all caught up.';

  @override
  String taskOverdueByDays(int days) {
    String _temp0 = intl.Intl.pluralLogic(
      days,
      locale: localeName,
      other: '$days days overdue',
      one: '1 day overdue',
    );
    return '$_temp0';
  }

  @override
  String get certificateTitle => 'Report of thorough examination';

  @override
  String templateLabel(String id) {
    return 'Template $id';
  }

  @override
  String get savedLabel => 'Saved';

  @override
  String get savingLabel => 'Saving…';

  @override
  String stepOfTotalLabel(int step, int total) {
    return 'Step $step of $total';
  }

  @override
  String get examinationDetailsTitle => 'Examination details';

  @override
  String get itemInformationTitle => 'Item information';

  @override
  String get examinationQuestionsTitle => 'Examination questions';

  @override
  String get defectsTitle => 'Defects & remedial action';

  @override
  String get conclusionTitle => 'Conclusion';

  @override
  String get certificateNumberLabel => 'Certificate number';

  @override
  String get clientAndLocationLabel => 'Client and location';

  @override
  String get clientRepresentativeLabel => 'Client representative';

  @override
  String get examinationDateLabel => 'Examination date';

  @override
  String get nextExaminationDateLabel => 'Next examination date';

  @override
  String get standardOfInspectionLabel => 'Standard of inspection';

  @override
  String get testTypeLabel => 'Test type';

  @override
  String get selectDateHint => 'Select date';

  @override
  String get selectOptionHint => 'Select an option';

  @override
  String get inspectedItemLabel => 'Inspected item';

  @override
  String get manufacturerLabel => 'Manufacturer';

  @override
  String get modelYearLabel => 'Model / year of manufacture';

  @override
  String get maxWorkingRateLabel => 'Max. working rate';

  @override
  String get serialNumberLabel => 'Serial / chassis number';

  @override
  String get ownerIdLabel => 'Owner ID';

  @override
  String get functionCheckLabel => 'Function check';

  @override
  String get ndtLabel => 'NDT';

  @override
  String get passOption => 'Pass';

  @override
  String get failOption => 'Fail';

  @override
  String get naOption => 'N/A';

  @override
  String get yesOption => 'Yes';

  @override
  String get noOption => 'No';

  @override
  String get questionFirstExamination =>
      'Is this the first examination after installation or assembly at a new site or location?';

  @override
  String get questionInstalledCorrectly =>
      'Has the equipment been installed correctly?';

  @override
  String get examinationCarriedOutLabel => 'Was the examination carried out:';

  @override
  String get questionWithin6Months => 'Within an interval of 6 months?';

  @override
  String get questionWithin12Months => 'Within an interval of 12 months?';

  @override
  String get questionExaminationScheme =>
      'In accordance with an examination scheme?';

  @override
  String get questionExceptionalCircumstances =>
      'After the occurrence of exceptional circumstances?';

  @override
  String get defectDescriptionLabel =>
      'Any part found to have a defect which is or could become a danger to persons, and a description of the defect';

  @override
  String get defectDescriptionHint => 'Leave empty if there is none';

  @override
  String get defectsOptionalSubtitle =>
      'Optional — only if something was found';

  @override
  String get defectsRequiredWhenNotSafeSubtitle =>
      'Optional, except the defect description: it\'s needed when the result is Unsatisfactory';

  @override
  String get existingDangerLabel =>
      'Is the above an existing or imminent danger to persons? (a reportable defect)';

  @override
  String get futureDangerLabel =>
      'Is the above a defect which is not yet, but could become, a danger to persons?';

  @override
  String get futureDangerByLabel => 'If yes, the date by when';

  @override
  String get repairsRequiredLabel =>
      'Repair, renewal or alteration required to remedy the defect';

  @override
  String get testsCarriedOutLabel =>
      'Tests carried out as part of the examination';

  @override
  String get existingDangerShortLabel => 'Existing danger';

  @override
  String get potentialDangerShortLabel => 'Potential danger';

  @override
  String get safeToOperateOption => 'Satisfactory';

  @override
  String get safeWithConditionsOption =>
      'Safe with conditions (fix in 14 days)';

  @override
  String get notSafeOption => 'Unsatisfactory';

  @override
  String get previewAction => 'Preview';

  @override
  String get submitToTechnicalManagerAction => 'Submit to technical manager';

  @override
  String get confirmSubmitCertificateTitle => 'Submit this certificate?';

  @override
  String get confirmSubmitCertificateMessage =>
      'Once submitted, you won\'t be able to make further changes.';

  @override
  String get submitAction => 'Submit';

  @override
  String get okAction => 'OK';

  @override
  String get submitAllAction => 'Submit all certificates';

  @override
  String get submitAllHint =>
      'Sends every certificate to the technical manager together. Every machine must be complete.';

  @override
  String get confirmSubmitAllTitle => 'Submit all certificates?';

  @override
  String get confirmSubmitAllMessage =>
      'Every machine goes to the technical manager at once. You can\'t change them unless they are returned.';

  @override
  String get submitAllIncompleteTitle => 'Some certificates are not ready';

  @override
  String get submitAllIncompleteMessage =>
      'Nothing was sent. Finish these first:';

  @override
  String get certificatesSubmittedMessage => 'Sent to the technical manager.';

  @override
  String get saveAndBackAction => 'Save and go back';

  @override
  String get reviewWholeJobHint =>
      'Approve or return the whole job from the job summary.';

  @override
  String get certificateSubmittedMessage => 'Certificate submitted.';

  @override
  String get upcomingBadge => 'Upcoming';

  @override
  String get doneBadge => 'Done';

  @override
  String get returnedBadge => 'Returned';

  @override
  String get myCertificatesTitle => 'My certificates';

  @override
  String get statNeedsAction => 'Needs action';

  @override
  String get statAwaitingReview => 'Awaiting review';

  @override
  String get statSentThisMonth => 'Sent this month';

  @override
  String get searchCertificatesHint => 'Search client, equipment or cert no.';

  @override
  String get filterActionTab => 'Action';

  @override
  String get filterSubmittedTab => 'Submitted';

  @override
  String get filterSentTab => 'Sent';

  @override
  String get notYetSubmittedLabel => 'Not yet submitted';

  @override
  String draftPercentLabel(int percent) {
    return 'Draft · $percent%';
  }

  @override
  String get fixAndResubmitAction => 'Fix & resubmit';

  @override
  String get viewPdfAction => 'View PDF';

  @override
  String submittedRelativeLabel(String relative) {
    return 'Submitted $relative';
  }

  @override
  String get emptyCertificatesList => 'No certificates match.';

  @override
  String get certificateNotFound => 'Certificate details aren\'t available.';

  @override
  String get reviewNavReview => 'Review';

  @override
  String get reviewNavSent => 'Sent';

  @override
  String get reviewQueueTitle => 'Certificates to review';

  @override
  String get statToReview => 'To review';

  @override
  String get statReturned => 'Returned';

  @override
  String get waitingForSignatureTitle => 'Waiting for your signature';

  @override
  String get reviewAndSignAction => 'Review & sign';

  @override
  String byInspectorWhenLabel(String name, String when) {
    return 'By $name · $when';
  }

  @override
  String get reviewJobSummaryTitle => 'Review summary';

  @override
  String get equipmentToReviewTitle => 'Equipment to review';

  @override
  String get reviewBlockersTitle => 'Can\'t approve yet';

  @override
  String get reviewHistoryTitle => 'Earlier comments';

  @override
  String get resultSatisfactory => 'Satisfactory';

  @override
  String get resultUnsatisfactory => 'Unsatisfactory';

  @override
  String get approveAllAction => 'Approve all';

  @override
  String get rejectWithNotesAction => 'Reject with notes';

  @override
  String get examinationResultLabel => 'Examination result';

  @override
  String get modelYearShortLabel => 'Model / year';

  @override
  String examinationIntervalMonths(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count months',
      one: '1 month',
    );
    return '$_temp0';
  }

  @override
  String get confirmApproveAllTitle => 'Approve all certificates?';

  @override
  String certificatesSubmittedProgress(int submitted, int total) {
    return '$submitted of $total certificates submitted';
  }

  @override
  String todayAtTime(String time) {
    return 'today $time';
  }

  @override
  String get yesterdayLabel => 'yesterday';

  @override
  String get returnedToInspector => 'Returned to inspector';

  @override
  String returnedToInspectorNote(String note) {
    return 'Returned to inspector — $note';
  }

  @override
  String get emptyReviewQueue => 'Nothing is waiting for your signature.';

  @override
  String get sentCertificatesTitle => 'Sent certificates';

  @override
  String get emptySentCertificates => 'No certificates have been sent yet.';

  @override
  String sentToLabel(String email) {
    return 'Sent to $email';
  }

  @override
  String get reviewBadgeSafe => 'Safe';

  @override
  String get reviewBadgeConditions => 'With conditions';

  @override
  String get reviewBadgeNotSafe => 'Not safe';

  @override
  String get reviewResultSafe => 'Safe to operate';

  @override
  String get reviewResultConditions => 'Safe with conditions';

  @override
  String get reviewResultNotSafe => 'Not safe — out of service';

  @override
  String get reviewCertificateTitle => 'Review certificate';

  @override
  String get awaitingYouBadge => 'Awaiting you';

  @override
  String get reviewSummaryTitle => 'Summary';

  @override
  String get viewFullPdfAction => 'View full PDF';

  @override
  String get inspectedLabel => 'Inspected';

  @override
  String get nextDueLabel => 'Next due';

  @override
  String get yourCommentsLabel => 'Your comments';

  @override
  String get reviewCommentsHint => 'Add a note for the record (optional)';

  @override
  String get signHereTitle => 'Sign here';

  @override
  String get clearAction => 'Clear';

  @override
  String get savedSignatureTitle => 'Your signature';

  @override
  String get savedSignatureHint =>
      'Used on every certificate you approve. Change it in your Profile.';

  @override
  String get rememberSignatureLabel => 'Remember my signature for next time';

  @override
  String get signatureSheetTitle => 'Draw your signature';

  @override
  String get signatureSheetHint =>
      'Saved to your profile and used every time you approve a certificate.';

  @override
  String get returnAction => 'Return';

  @override
  String get approveAndSendAction => 'Approve certificate';

  @override
  String get approveRequirementsHint =>
      'Add your signature in your Profile to approve certificates.';

  @override
  String get confirmApproveTitle => 'Approve this certificate?';

  @override
  String confirmApproveMessage(String name) {
    return 'It will be signed as $name and passed to the coordinator to send to the client.';
  }

  @override
  String get approveConfirmAction => 'Approve';

  @override
  String get returnToInspectorTitle => 'Return to inspector';

  @override
  String get returnReasonLabel => 'What needs to change?';

  @override
  String get returnReasonHint =>
      'e.g. Add photos of the landing door interlock';

  @override
  String get returnReasonRequired =>
      'Add a reason so the inspector knows what to fix.';

  @override
  String get returnConfirmAction => 'Return';

  @override
  String get certificateApprovedMessage =>
      'Certificate approved and signed. The coordinator will send it to the client.';

  @override
  String get statToSend => 'To send';

  @override
  String get statDelivered => 'Delivered';

  @override
  String get deliverCertificatesTitle => 'Certificates to hand over';

  @override
  String get emailPreviewTitle => 'Email to the client';

  @override
  String get certificateDeliveredNoEmailMessage =>
      'Job marked as delivered, but the email to the client wasn\'t sent.';

  @override
  String get sendToClientAction => 'Send to client';

  @override
  String get sendCertificateTitle => 'Send certificate';

  @override
  String get previewEmailAction => 'Preview email';

  @override
  String get emailToLabel => 'To';

  @override
  String get emailCcLabel => 'Cc';

  @override
  String get emailCcHint => 'Add a cc address';

  @override
  String get emailCcAddAction => 'Add';

  @override
  String emailCcLimit(int count) {
    return 'You can cc up to $count people.';
  }

  @override
  String get emailSubjectLabel => 'Subject';

  @override
  String get emailBodyLabel => 'Message';

  @override
  String get emailAttachmentsTitle => 'Certificates attached';

  @override
  String get emailInvalidAddress => 'Enter a valid email address.';

  @override
  String get emailCannotSendTitle => 'Can\'t send yet';

  @override
  String get emailFromLabel => 'From';

  @override
  String get quoteEmailDisabledNotice =>
      'Emailing is switched off, so sending only updates the quotation. Nothing is emailed to the client.';

  @override
  String get quoteEmailSignatureHint =>
      'Your signature and the email you\'re replying to are added automatically.';

  @override
  String get quoteEmailUseAction => 'Use this email';

  @override
  String get quoteEmailAttachmentLabel => 'Attached quotation';

  @override
  String get emailFilesTitle => 'More files';

  @override
  String get emailFilesHint =>
      'Sent with the quotation, after the proposal PDF.';

  @override
  String get emailAddFileAction => 'Add a file';

  @override
  String get emailRemoveFileAction => 'Remove file';

  @override
  String emailFilesLimit(int count) {
    return 'You can attach up to $count files.';
  }

  @override
  String emailFilesTooLarge(int mb) {
    return 'The files can weigh $mb MB in all.';
  }

  @override
  String get emailFileReadFailed => 'That file could not be read.';

  @override
  String get quoteEmailStandardSubtitle =>
      'Preview and edit it before sending.';

  @override
  String get quoteEmailEditedSubtitle => 'Reviewed — it goes out as shown.';

  @override
  String quoteEmailEditedToSubtitle(String email) {
    return 'To $email · ready to send';
  }

  @override
  String get quoteEmailPreviewEditAction => 'Preview & edit';

  @override
  String get deliverySentTitle => 'Sent to the client';

  @override
  String get deliveryErrorInvalidAddress =>
      'One of the email addresses looks wrong. Check To and Cc and try again.';

  @override
  String get deliveryErrorNoRecipient =>
      'There\'s no email address for the client. Enter one in To.';

  @override
  String get deliveryErrorMailRefused =>
      'The mail server refused the email. Nothing was sent or changed: press Send again.';

  @override
  String get deliveryErrorConflict =>
      'This job can\'t be sent right now. Go back and refresh it.';

  @override
  String get confirmSendTitle => 'Send to client?';

  @override
  String confirmSendMessage(String email) {
    return 'The email goes to $email with the certificates attached.';
  }

  @override
  String get previewFinalPdfAction => 'Preview final PDF';

  @override
  String get verificationCodeLabel => 'QR verification code';

  @override
  String get noVerificationCodeHint =>
      'Approved before QR codes were introduced, so its QR has no code.';

  @override
  String get certificateSentMessage =>
      'Email sent to the client with the certificates attached.';

  @override
  String get awaitingCoordinatorLabel => 'With the coordinator to send';

  @override
  String get certificateReturnedMessage =>
      'Certificate returned to the inspector.';

  @override
  String get dateRangeTitle => 'Select dates';

  @override
  String get dateRangeStartLabel => 'Start';

  @override
  String get dateRangeEndLabel => 'End';

  @override
  String get dateRangeSelectHint => 'Tap a start date.';

  @override
  String get dateRangePickEndHint =>
      'Tap an end date, or confirm for a single day.';

  @override
  String get dateRangeReadyHint => 'Ready to confirm.';

  @override
  String get previousMonthTooltip => 'Previous month';

  @override
  String get nextMonthTooltip => 'Next month';

  @override
  String get confirmAction => 'Confirm';

  @override
  String get downloadPdfAction => 'Download PDF';

  @override
  String get preparingPdfMessage => 'Preparing your PDF…';

  @override
  String get pdfPreviewFailedMessage => 'Couldn\'t prepare the PDF.';

  @override
  String get pdfDownloadFailedMessage =>
      'Couldn\'t download the PDF. Try again.';

  @override
  String get timesheetTitle => 'Timesheet';

  @override
  String get timesheetTotalPriceLabel => 'Total';

  @override
  String get timesheetTimeLoggedLabel => 'Time logged';

  @override
  String timesheetLoggedProgress(int logged, int total) {
    return '$logged of $total tasks logged';
  }

  @override
  String get timesheetEmptyMonth => 'No accepted tasks this month.';

  @override
  String get timeSpentLabel => 'Time spent';

  @override
  String get priceLabel => 'Price';

  @override
  String get addTimeAndPriceAction => 'Log time & costs';

  @override
  String get timesheetSheetTitle => 'Time & costs';

  @override
  String get hoursLabel => 'Hours';

  @override
  String get minutesLabel => 'Minutes';

  @override
  String get errorMinutesRange => 'Minutes must be between 0 and 59.';

  @override
  String get errorTimeOrPriceRequired =>
      'Enter the time spent or a transportation cost.';

  @override
  String get timesheetSavedMessage => 'Saved to your timesheet.';

  @override
  String get timesheetPermissionDenied =>
      'You don\'t have access to this timesheet.';

  @override
  String durationHoursMinutes(int hours, int minutes) {
    return '${hours}h ${minutes}m';
  }

  @override
  String durationHours(int hours) {
    return '${hours}h';
  }

  @override
  String durationMinutes(int minutes) {
    return '${minutes}m';
  }

  @override
  String get timesheetStatusPending => 'Awaiting approval';

  @override
  String get timesheetStatusApproved => 'Approved';

  @override
  String get timesheetStatusReturned => 'Returned';

  @override
  String timesheetApprovedBy(String name) {
    return 'Approved by $name';
  }

  @override
  String timesheetReturnedBy(String name) {
    return 'Returned by $name';
  }

  @override
  String get timesheetLockedTooltip => 'Approved — can\'t be changed';

  @override
  String get timesheetActivitiesLabel => 'How the time was spent';

  @override
  String get timesheetActivityInspection => 'Inspection & load testing';

  @override
  String get timesheetExpensesLabel => 'Transportation costs';

  @override
  String get timesheetExpenseInternalTransport => 'Internal transportation';

  @override
  String get timesheetExpenseExternalTransport => 'External transportation';

  @override
  String get timesheetTransportationLabel => 'Transportation';

  @override
  String timesheetIncludingTransportation(String amount) {
    return 'Incl. $amount transportation';
  }

  @override
  String get timesheetActivityReport => 'Report preparation';

  @override
  String get timesheetActivityWaiting => 'Waiting';

  @override
  String get timesheetActivityUnpaidBreak => 'Unpaid break';

  @override
  String get timesheetElapsedLabel => 'Total elapsed';

  @override
  String get timesheetNetTimeLabel => 'Net working time';

  @override
  String get hourlyRateLabel => 'Hourly rate';

  @override
  String hourlyRatePerHour(String rate) {
    return '$rate / hour';
  }

  @override
  String get hourlyRateSetPrompt => 'Set your hourly rate';

  @override
  String get hourlyRateSheetTitle => 'Hourly rate';

  @override
  String get hourlyRateSheetHint =>
      'Your price on each task is worked out from this: the net working time × your hourly rate. It applies to entries you save from now on — entries already logged keep the rate they were saved with.';

  @override
  String get errorHourlyRateRequired => 'Enter an hourly rate.';

  @override
  String get hourlyRateSavedMessage => 'Hourly rate saved.';

  @override
  String timesheetPriceFormula(String time, String rate) {
    return '$time × $rate per hour';
  }

  @override
  String get timesheetRateMissing =>
      'Set your hourly rate on the Timesheet tab to price this entry.';

  @override
  String get timesheetShowDetails => 'Details';

  @override
  String get timesheetHideDetails => 'Hide details';

  @override
  String get timesheetLockedLabel => 'Locked';

  @override
  String timesheetExcludingBreak(String duration) {
    return 'Excl. $duration break';
  }

  @override
  String timesheetPricePlusTransport(String price, String transport) {
    return 'Price $price\n+ $transport transport';
  }

  @override
  String get previewProposal => 'Preview proposal';

  @override
  String get proposalTitle => 'Technical and Commercial Proposal';

  @override
  String get fixedPricePerVisit => 'Fixed price per visit';

  @override
  String get scopeOfWorkLabel => 'Scope of work';

  @override
  String get scopeOfWorkEmpty => 'No points yet — add what the visit covers';

  @override
  String get addScopePoint => 'Add a point';

  @override
  String get proposalNotesLabel => 'Notes on the proposal';

  @override
  String get proposalNotesHelp =>
      'Tap a point to edit it, drag the handle to reorder.';

  @override
  String get addNote => 'Add a note';

  @override
  String get removeNote => 'Remove point';

  @override
  String proposalNotesCount(int count) {
    return '$count points';
  }

  @override
  String proposalNotesStandard(int count) {
    return 'Standard notes · $count points';
  }

  @override
  String get resetNotes => 'Reset to standard';

  @override
  String get newTotalPriceLabel => 'New total price';

  @override
  String get errorTotalPriceRequired => 'Enter the new total price.';

  @override
  String get newPriceSent => 'New price sent.';

  @override
  String get replyToRequestAction => 'Reply to request';

  @override
  String get machinesTitle => 'Items';

  @override
  String machinesProgress(int submitted, int total) {
    return '$submitted of $total submitted';
  }

  @override
  String get machinesEmpty => 'No items on this job.';

  @override
  String get startInspectionAction => 'Start inspection';

  @override
  String get machineStartFirstHint => 'Start the inspection first';

  @override
  String get inspectionStepStartTitle => 'Start the inspection';

  @override
  String get inspectionStepStartHint =>
      'Let the coordinator know you\'re on site.';

  @override
  String get inspectionStepFillTitle => 'Fill in each item\'s checklist';

  @override
  String get inspectionStepFillHint =>
      'Unlocks once the inspection has started.';

  @override
  String get machineActionFillIn => 'Fill in';

  @override
  String get machineActionFixResubmit => 'Fix and resubmit';

  @override
  String get machineActionReview => 'Review';

  @override
  String get machineActionView => 'View';

  @override
  String get machineStatusNotStarted => 'Not started';

  @override
  String get machineStatusDraft => 'Draft';

  @override
  String get machineStatusSubmitted => 'Submitted';

  @override
  String get machineStatusReturned => 'Returned';

  @override
  String get machineStatusApproved => 'Approved';

  @override
  String get machineStatusDelivered => 'Delivered';

  @override
  String machineChecklistProgress(int answered, int total) {
    return '$answered of $total rows';
  }

  @override
  String checklistOfTotal(int answered, int total) {
    return '$answered of $total';
  }

  @override
  String get checklistRowsAnswered => 'rows answered';

  @override
  String get machineModelLabel => 'Model';

  @override
  String get machineSerialShort => 'S/N';

  @override
  String get machineQtyShort => 'Qty';

  @override
  String get certListQuotation => 'Quotation';

  @override
  String get certListCertificate => 'Certificate';

  @override
  String machineQuantityLabel(int count) {
    return '× $count';
  }

  @override
  String machineCertificateNumber(String number) {
    return 'Certificate no. $number';
  }

  @override
  String get machineReviewNoteLabel => 'Reviewer\'s note';

  @override
  String get machineMissingLabel => 'Still missing before submitting';

  @override
  String get machineHeaderSection => 'Examination details';

  @override
  String get machineFieldsSection => 'Machine information';

  @override
  String get machineNotesSection => 'Notes';

  @override
  String get machineHeaderClient => 'Client';

  @override
  String get machineHeaderAddress => 'Address';

  @override
  String get machineHeaderRepresentative => 'Representative';

  @override
  String get machineHeaderInspectedItem => 'Inspected item';

  @override
  String get machineHeaderStandards => 'Standards';

  @override
  String get machineHeaderLastExamination => 'Last examination';

  @override
  String get machineHeaderNextExamination => 'Next examination due';

  @override
  String get machineHeaderInspector => 'Inspector';

  @override
  String get machineChecklistYes => 'Yes';

  @override
  String get machineChecklistNo => 'No';

  @override
  String get machineChecklistNa => 'N/A';

  @override
  String get machineChecklistTitle => 'Checklist';

  @override
  String get sentSearchHint => 'Search certificate, quotation or client';

  @override
  String sentCertificatesCount(int count) {
    String _temp0 = intl.Intl.pluralLogic(
      count,
      locale: localeName,
      other: '$count certificates',
      one: '1 certificate',
    );
    return '$_temp0';
  }

  @override
  String get sentSummaryAllDelivered => 'all delivered to clients';

  @override
  String sentSummaryMixed(int delivered, int waiting) {
    return '$delivered delivered · $waiting with the coordinator';
  }

  @override
  String sentGroupSent(String date) {
    return 'Sent $date';
  }

  @override
  String sentGroupApproved(String date) {
    return 'Approved $date';
  }

  @override
  String sentInspectedOn(String date) {
    return 'Inspected $date';
  }

  @override
  String get sentStatusWithCoordinator => 'With coordinator';

  @override
  String get sentNoResults => 'No certificates match your search.';

  @override
  String get sentNoResultsHint =>
      'Try a different certificate number, quotation or client.';

  @override
  String get reportsTitle => 'Reports';

  @override
  String get reportsAddAction => 'Add report';

  @override
  String get reportsEmpty => 'No reports attached yet.';

  @override
  String get reportsEmptyReadOnly => 'No reports were attached to this job.';

  @override
  String reportsLimitsHint(int files, int fileMb, int totalMb) {
    return 'Up to $files files, $fileMb MB each and $totalMb MB in all. PDF, images, text and Office files.';
  }

  @override
  String reportsExpiry(String date) {
    return 'These files will be deleted on $date.';
  }

  @override
  String get reportsWholeJob => 'Whole job';

  @override
  String get reportsMachineSheetTitle => 'Which machine is this report for?';

  @override
  String get reportsMachineSheetHint =>
      'Optional. Pick “Whole job” if it covers more than one.';

  @override
  String get reportsRemoveTitle => 'Remove this report?';

  @override
  String reportsRemoveMessage(String name) {
    return '$name will be removed from the job.';
  }

  @override
  String get reportsRemoveAction => 'Remove';

  @override
  String get reportsRemoveTooltip => 'Remove report';

  @override
  String get reportsDownloadAllAction => 'Download all (ZIP)';

  @override
  String get reportsAdded => 'Report added.';

  @override
  String get reportsRemoved => 'Report removed.';

  @override
  String get reportsSaved => 'File saved.';

  @override
  String get reportsSaveFailed => 'The file could not be saved.';

  @override
  String get reportsSaveTooltip => 'Save a copy';

  @override
  String get reportsOpenFailed =>
      'No app on this device could open this file. Use Save a copy instead.';

  @override
  String get reportsImageFailed => 'This image could not be displayed.';

  @override
  String get reportsLoadError => 'The reports could not be loaded.';

  @override
  String get reportsErrorForbidden => 'You can\'t do that with this report.';

  @override
  String get reportsErrorNotTheReviewer =>
      'Only the technical manager reviewing this job can remove this report.';

  @override
  String get reportsErrorNotFound =>
      'That report is no longer there. Refresh and try again.';

  @override
  String get reportsErrorLocked =>
      'Reports can\'t be changed now: the job is no longer in progress or returned.';

  @override
  String get reportsErrorLimit =>
      'The job has reached its report limit. Remove a file first.';

  @override
  String get reportsErrorNotApproved =>
      'Reports are available once the certificates are approved.';

  @override
  String get reportsErrorBadRequest =>
      'The file was refused. Check its type and size.';

  @override
  String get reportsErrorType =>
      'That file type isn\'t accepted. Use PDF, PNG, JPG, GIF, TXT, CSV or an Office file.';

  @override
  String get reportsErrorHeic =>
      'HEIC photos aren\'t accepted. Convert it to JPEG first.';

  @override
  String get reportsErrorEmpty => 'That file is empty.';

  @override
  String reportsErrorTooLarge(int mb) {
    return 'That file is over $mb MB.';
  }

  @override
  String get reportsErrorUnreadable => 'That file could not be read.';

  @override
  String get deliveryReportsTitle => 'Reports from the inspector';

  @override
  String get deliveryReportsHint =>
      'They are sent with the certificates. Untick any you don\'t want to send.';

  @override
  String deliveryEmailSize(String size, String limit) {
    return 'Email size: $size of $limit';
  }

  @override
  String deliveryEmailTooLarge(String limit) {
    return 'With these reports the email is over the $limit limit. Untick some reports.';
  }

  @override
  String get deliveryErrorEmailTooLarge =>
      'The email is too large with these reports. Nothing was sent. Untick some reports and send again.';

  @override
  String get addMachineAction => 'Add machine';

  @override
  String get machinesNoneYetTitle => 'No machines yet';

  @override
  String get machinesNoneYetMessage => 'Add the machines you find on site.';

  @override
  String get addMachineClientTab => 'The client\'s machines';

  @override
  String get addMachineNewTab => 'A new machine';

  @override
  String get availableMachinesSearchHint =>
      'Search name, serial number or model';

  @override
  String get availableMachinesEmptyTitle => 'No machines to choose from';

  @override
  String get availableMachinesEmptyMessage =>
      'None is registered for this client, or they are all in the job already.';

  @override
  String get availableMachinesNoMatch => 'No machine matches your search';

  @override
  String get availableMachinesError => 'Couldn\'t load the client\'s machines.';

  @override
  String get addMachineChooseAction => 'Add';

  @override
  String get machineTypeLabel => 'Type';

  @override
  String get machineTypeHint => 'Choose the type';

  @override
  String get machineTypeSearchHint => 'Search types';

  @override
  String get machineTypeNoMatch => 'No type matches your search.';

  @override
  String get machineTypeRequired => 'Choose the type.';

  @override
  String get machineSerialNumberLabel => 'Serial number';

  @override
  String get machineNoSerialCheck => 'No serial number on the machine';

  @override
  String get machineSerialRequired =>
      'Enter the serial number, or tick the box below if there is none.';

  @override
  String get machineSerialNoDigit =>
      'A serial number has at least one digit. If there is none, tick the box below.';

  @override
  String get machineGearHint => 'Type its serial numbers in its certificate.';

  @override
  String machineQuantityInvalid(int max) {
    return 'Enter a quantity from 1 to $max.';
  }

  @override
  String get machineSwlLabel => 'SWL';

  @override
  String optionalFieldLabel(String label) {
    return '$label (optional)';
  }

  @override
  String get machineLocationUnknown =>
      'The saved location couldn\'t be read. Enter it again, or it will be cleared when you save.';

  @override
  String get machineDetailsLoadError =>
      'Couldn\'t load this machine\'s details.';

  @override
  String get machineAddedMessage => 'Machine added.';

  @override
  String get machineAddedOpenFromList =>
      'Machine added. Open it from the list to fill in its certificate.';

  @override
  String get machineDetailsSaved => 'Machine details saved.';

  @override
  String get machineRemovedMessage => 'Machine removed.';

  @override
  String get machineRemoveTitle => 'Remove this machine?';

  @override
  String machineRemoveMessage(String name) {
    return '$name will be taken out of this job.';
  }

  @override
  String get machineAlreadyInJob => 'This machine is already in the job';

  @override
  String get machineChangeForbidden =>
      'You can\'t change the machines of this job.';

  @override
  String get machineChangeNoAnswer =>
      'No answer from the server. Your change may have been saved: check the list before trying again.';
}
