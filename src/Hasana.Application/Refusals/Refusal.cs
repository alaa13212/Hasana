using Hasana.Application.Invites;
using Hasana.Application.Workload;

namespace Hasana.Application.Refusals;

/// <summary>A plain reason code for a request Hasana refuses, which the interface shows in the member's language.</summary>
public enum Refusal
{
    /// <summary>The install is already set up.</summary>
    AlreadySetUp,

    /// <summary>The organisation name is empty, longer than the limit or holds a control character.</summary>
    MissingOrganisationName,

    /// <summary>The time zone is not an IANA time zone, such as Asia/Riyadh.</summary>
    UnknownTimeZone,

    /// <summary>The work week has no days, or a value that is not a day of the week.</summary>
    InvalidWorkWeek,

    /// <summary>The language is not one Hasana lists.</summary>
    UnlistedLanguage,

    /// <summary>The person's name is empty, longer than the limit or holds a control character.</summary>
    MissingName,

    /// <summary>The email is not a single bare address, such as huda@example.com.</summary>
    InvalidEmail,

    /// <summary>No email was typed to sign in with.</summary>
    MissingEmail,

    /// <summary>The password is shorter than the minimum length.</summary>
    ShortPassword,

    /// <summary>No password was typed to sign in with.</summary>
    MissingPassword,

    /// <summary>No password account has this email and password.</summary>
    WrongEmailOrPassword,

    /// <summary>Only a workspace admin may do this.</summary>
    NotWorkspaceAdmin,

    /// <summary>The member capacity is not a whole number of at least 1.</summary>
    InvalidMemberCapacity,

    /// <summary>The Backlog completion window is not a whole number of days, at least 1.</summary>
    InvalidBacklogCompletionWindow,

    /// <summary>The completion window is not a whole number of days, at least 1.</summary>
    InvalidCompletionWindow,

    /// <summary>A Due date reason preset has no name or a name longer than the limit, or there are too many presets.</summary>
    InvalidDueDateReasonPreset,

    /// <summary>Two Due date reason presets have the same name.</summary>
    DuplicateDueDateReasonPreset,

    /// <summary>A Due date reason preset is named Other, which always follows the presets.</summary>
    OtherDueDateReasonPreset,

    /// <summary>The attachment size limit is under 1 megabyte or over the install's upload ceiling.</summary>
    InvalidAttachmentSizeLimit,

    /// <summary>The person invited already has a password account.</summary>
    AlreadyHasPasswordAccount,

    /// <summary>No invite waits under this id: it was accepted, cancelled or removed with a change of its person's account, or never sent.</summary>
    UnknownInvite,

    /// <summary>The invite link is not one Hasana sent, it was used, removed or replaced by a newer one, or the admin who sent it is no longer an active workspace admin.</summary>
    InvalidInviteLink,

    /// <summary>The invite went unused for <see cref="InviteLink.LIFETIME" />; a workspace admin can resend it.</summary>
    InviteExpired,

    /// <summary>The password reset link is not one Hasana sent, was used or removed, or expired.</summary>
    InvalidPasswordResetLink,

    /// <summary>This install sends no email, so it cannot email a password reset link.</summary>
    EmailNotSetUp,

    /// <summary>Password sign-in is off; people sign in through the sign-in provider.</summary>
    PasswordSignInOff,

    /// <summary>No sign-in provider is connected.</summary>
    NoSignInProvider,

    /// <summary>The issuer address is not an https address with no query, such as https://login.example.com.</summary>
    InvalidIssuer,

    /// <summary>The client id is empty or longer than the limit.</summary>
    MissingClientId,

    /// <summary>The client secret is empty or longer than the limit.</summary>
    MissingClientSecret,

    /// <summary>The allowed email domains are empty, or one is not a domain such as alnoor.example.</summary>
    InvalidAllowedDomains,

    /// <summary>Hasana could not read the provider's OpenID Connect configuration at the issuer address, or it gives no https token address.</summary>
    ProviderUnreachable,

    /// <summary>The sign-in provider does not answer, or not as one, while someone who is no workspace admin signs in.</summary>
    ProviderNotAnswering,

    /// <summary>Whoever runs the install has not set the key that encrypts organisation secrets.</summary>
    SecretKeyNotSet,

    /// <summary>The sign-in provider's answer was missing, failed its checks or came too late; sign-in starts again.</summary>
    ProviderSignInFailed,

    /// <summary>The sign-in provider has not verified the email of the account that signed in.</summary>
    ProviderEmailNotVerified,

    /// <summary>The email is not on one of the allowed email domains.</summary>
    ProviderEmailNotAllowed,

    /// <summary>The person with this email already signs in with another account at the sign-in provider.</summary>
    EmailLinkedToAnotherProviderAccount,

    /// <summary>Password sign-in can be turned off only by a workspace admin who has signed in through the provider.</summary>
    ProviderSignInNotTried,

    /// <summary>With these sign-in settings no workspace admin could sign in.</summary>
    NoAdminCouldSignIn,

    /// <summary>The sign-in provider stays connected while password sign-in is off.</summary>
    DisconnectNeedsPasswordSignIn,

    /// <summary>The sign-in provider stays connected while its groups are the Team source.</summary>
    DisconnectNeedsHasanaTeams,

    /// <summary>The sign-in provider stays connected while no active workspace admin has a password.</summary>
    DisconnectNeedsAdminPassword,

    /// <summary>Only workspace admins may do this.</summary>
    WorkspaceAdminsOnly,

    /// <summary>The admin sign-in link is unknown, already used, removed or expired.</summary>
    InvalidAdminSignInLink,

    /// <summary>The team name is empty, longer than the limit or holds a control character.</summary>
    MissingTeamName,

    /// <summary>No team was picked.</summary>
    MissingTeam,

    /// <summary>No team has this id.</summary>
    UnknownTeam,

    /// <summary>No person was picked.</summary>
    MissingPerson,

    /// <summary>No person in the workspace has this id.</summary>
    UnknownPerson,

    /// <summary>The role is not Lead, Dispatcher, Member or Guest.</summary>
    UnknownRole,

    /// <summary>Only a workspace admin creates a team at the top of the tree, and only they or a lead of the team or a team above create a sub-team.</summary>
    TeamCreationNotAllowed,

    /// <summary>Only a workspace admin or a lead of the team or a team above renames it.</summary>
    TeamRenameNotAllowed,

    /// <summary>Only a workspace admin or a lead of the team or a team above adds people to it, removes them or sets their role.</summary>
    MembershipChangeNotAllowed,

    /// <summary>Only a workspace admin places a team under another parent.</summary>
    TeamMoveNotAllowed,

    /// <summary>A team cannot be placed under itself or a team below it.</summary>
    TeamBelowItself,

    /// <summary>The project name is empty, longer than the limit or holds a control character.</summary>
    MissingProjectName,

    /// <summary>The project kind is not Delivery or Backlog.</summary>
    UnknownProjectKind,

    /// <summary>The visibility of a project, portfolio or goal is not Public or Private.</summary>
    UnknownVisibility,

    /// <summary>The Status cadence is not weekly, every 2 weeks, monthly, off or, for a goal, quarterly.</summary>
    UnknownStatusCadence,

    /// <summary>The Shift mode is not None, Maintain buffer or Consume buffer.</summary>
    UnknownShiftMode,

    /// <summary>No project has this id.</summary>
    UnknownProject,

    /// <summary>The section name is empty, longer than the limit or holds a control character.</summary>
    MissingSectionName,

    /// <summary>No section of the project has this id.</summary>
    UnknownSection,

    /// <summary>The task a move names as its neighbour is not another task of the section it moves to.</summary>
    NeighbourNotInSection,

    /// <summary>No task was picked.</summary>
    MissingTask,

    /// <summary>No task has this id.</summary>
    UnknownTask,

    /// <summary>The task name is empty or longer than the limit.</summary>
    MissingTaskName,

    /// <summary>The description is longer than the limit.</summary>
    DescriptionTooLong,

    /// <summary>The comment is empty.</summary>
    MissingComment,

    /// <summary>The comment is longer than the limit.</summary>
    CommentTooLong,

    /// <summary>No comment the caller may see has this id.</summary>
    UnknownComment,

    /// <summary>Only a comment's author, or for a Rule's comment whoever works on the projects of the Rule's team, or triages the Intake the Rule belongs to, deletes it or restores it from the task; a workspace admin restores any comment from the deleted list.</summary>
    CommentChangeNotAllowed,

    /// <summary>The status is not one of the task statuses.</summary>
    UnknownStatus,

    /// <summary>Only a lead or Dispatcher of the team or a team above assigns its tasks when it is lead-only; a member assigns otherwise, and a Guest or an outsider never does unless they lead or dispatch for a team above it.</summary>
    AssignmentNotAllowed,

    /// <summary>The person to assign is a Guest of the team, and Guests are never assigned.</summary>
    GuestCannotBeAssigned,

    /// <summary>The person to assign belongs to no team that the task can go to.</summary>
    AssigneeNotInTeam,

    /// <summary>Only people who work on the owning team's projects, as its lead, Dispatcher or member, or as lead or Dispatcher of a team above it, create and change them.</summary>
    ProjectChangeNotAllowed,

    /// <summary>The name of a custom field or Portfolio field is empty, longer than the limit or holds a control character.</summary>
    MissingFieldName,

    /// <summary>Another custom field of the project, or another Portfolio field of the portfolio, already has this name, ignoring case.</summary>
    DuplicateFieldName,

    /// <summary>The field kind is unknown, or a Portfolio field's is not Text, Number or Dropdown.</summary>
    UnknownFieldKind,

    /// <summary>A field that is no Dropdown has options.</summary>
    FieldOptionsOutsideDropdown,

    /// <summary>A Dropdown has no options.</summary>
    MissingFieldOptions,

    /// <summary>An option of a Dropdown is blank, too long or holds a control character.</summary>
    MissingFieldOptionName,

    /// <summary>Two options of a Dropdown share a name, ignoring case.</summary>
    DuplicateFieldOption,

    /// <summary>No field was picked.</summary>
    MissingField,

    /// <summary>No custom field has this id, or no Portfolio field of a portfolio the person may read.</summary>
    UnknownField,

    /// <summary>The value does not fit the field: of another kind, text too long, an option the field does not have, or a duration that cannot be read, is negative or too long, or is not in whole minutes.</summary>
    InvalidFieldValue,

    /// <summary>The custom field is off its project's list, or the task no longer lives in that project.</summary>
    FieldNotOnTask,

    /// <summary>An edit of a Dropdown lacks an option the field has, or names one it does not have.</summary>
    FieldOptionRemoved,

    /// <summary>The tag name is empty, longer than the limit or holds a control character.</summary>
    MissingTagName,

    /// <summary>No tag the caller may use has this id.</summary>
    UnknownTag,

    /// <summary>Another tag already has this name, ignoring case.</summary>
    DuplicateTagName,

    /// <summary>The colour is not one a tag can have.</summary>
    UnknownTagColour,

    /// <summary>The task lives in no other project, and a task always keeps one.</summary>
    TaskNeedsAHome,

    /// <summary>The task does not live in this project.</summary>
    TaskNotInProject,

    /// <summary>The password account has an authenticator code, and sign-in came without one.</summary>
    AuthenticatorCodeRequired,

    /// <summary>The authenticator code does not match, or was already used.</summary>
    WrongAuthenticatorCode,

    /// <summary>The password account already has an authenticator code; remove it before adding another.</summary>
    AuthenticatorCodeAlreadySet,

    /// <summary>The password account has no authenticator code.</summary>
    AuthenticatorCodeNotSet,

    /// <summary>The workspace admin who turns on required authenticator codes has a password account without one.</summary>
    OwnAuthenticatorCodeMissing,

    /// <summary>The person has no password account, so no password to reset or change and no authenticator code.</summary>
    NoPasswordAccount,

    /// <summary>A workspace admin deactivated this person, so they cannot sign in, give a verdict, decide, or ask for or be given access.</summary>
    PersonDeactivated,

    /// <summary>A workspace admin cannot deactivate themselves.</summary>
    CannotDeactivateYourself,

    /// <summary>Too many authenticator codes were wrong in a row; every code is refused for a while, whether or not it is right.</summary>
    TooManyAuthenticatorCodeAttempts,

    /// <summary>The password is not the current one of the session's person.</summary>
    WrongPassword,

    /// <summary>Too many passwords were wrong in a row while adding an authenticator code; every password is refused there for a while, whether or not it is right.</summary>
    TooManyPasswordAttempts,

    /// <summary>Too many passwords were wrong in a row for one email, at sign-in and to change the password; every password for it is refused until a minute after the last wrong one that was checked, whether or not it is right.</summary>
    TooManySignInAttempts,

    /// <summary>The sign-in provider's token left out the groups claim, which the Team source needs.</summary>
    ProviderGroupsMissing,

    /// <summary>Team memberships follow the sign-in provider's groups, so Hasana does not change them.</summary>
    MembershipsFollowProvider,

    /// <summary>No group is mapped to workspace admin, so nobody would stay a workspace admin under the provider's groups.</summary>
    NoAdminGroupMapped,

    /// <summary>The workspace admin switching to the provider's groups has not signed in through the provider, or their last sign-in there brought no group mapped to workspace admin.</summary>
    NotInAdminGroup,

    /// <summary>The email domain of the workspace admin switching to the provider's groups is not among those the sign-in provider may sign in.</summary>
    OwnDomainNotAllowed,

    /// <summary>The group name is empty or longer than the limit.</summary>
    MissingGroupName,

    /// <summary>No group mapping has this id.</summary>
    UnknownGroupMapping,

    /// <summary>The Team source is not Hasana or the provider's groups.</summary>
    UnknownTeamSource,
    /// <summary>No Inbox item of the caller has this id, or the task it is about is not one they may read.</summary>
    UnknownInboxItem,
    /// <summary>An Inbox item to put away or back changed after it was read.</summary>
    InboxItemChangedSince,
    /// <summary>The snooze period is not one of the named periods.</summary>
    UnknownSnoozePeriod,

    /// <summary>Only a task's assignee returns it to the team's Intake.</summary>
    NotTheAssignee,

    /// <summary>Only a task's assignee hands it off to another team.</summary>
    HandOffNotAllowed,

    /// <summary>A closed task does not go back to the Intake, which lists open tasks only.</summary>
    ClosedTaskNotReturned,

    /// <summary>A task is returned to the Intake with a note.</summary>
    MissingNote,

    /// <summary>The note is longer than the limit.</summary>
    NoteTooLong,

    /// <summary>A review names no reviewer, or none of its reviewers may review any more.</summary>
    MissingReviewer,

    /// <summary>A review names the same person twice.</summary>
    DuplicateReviewer,

    /// <summary>The person asking for a review is one of its reviewers.</summary>
    AuthorCannotReview,

    /// <summary>Someone asked to review, named as a Required reviewer of a project or template, or giving a verdict is a Guest of the team whose work it is, and Guests never review.</summary>
    GuestCannotReview,

    /// <summary>The approval rule is not all, any one or a number of the reviewers.</summary>
    UnknownApprovalRule,

    /// <summary>The number of Approves needed is missing, under 1 or over the number of reviewers.</summary>
    InvalidApprovalCount,

    /// <summary>The task already has a review; its next round asks the same reviewers.</summary>
    ReviewAlreadyRequested,

    /// <summary>The task has no review.</summary>
    NoReview,

    /// <summary>The current round is still waiting on its reviewers.</summary>
    ReviewStillPending,

    /// <summary>A closed task is reopened before a review of it is asked for.</summary>
    ClosedTaskNotReviewed,

    /// <summary>Only a review's reviewers give verdicts on it.</summary>
    NotAReviewer,

    /// <summary>The round answered was followed by another, or ended by a status set by hand.</summary>
    ReviewRoundOver,

    /// <summary>The reviewer already approved, requested changes or rejected in this round, and did not ask to change that.</summary>
    VerdictAlreadyGiven,

    /// <summary>The verdict is not Approve, Request changes, Reject or Comment.</summary>
    UnknownVerdict,

    /// <summary>Every verdict but Approve comes with a comment.</summary>
    MissingVerdictComment,

    /// <summary>The verdict's comment is longer than the limit.</summary>
    VerdictCommentTooLong,

    /// <summary>The task has an open review or Decision request, so its status is not set by hand.</summary>
    ReviewOrDecisionOpen,

    /// <summary>The status asked for is not To do, In progress or Done, the only ones a person sets by hand.</summary>
    StatusNotSetByHand,

    /// <summary>The task is closed as Approved, or as Rejected after a review rejected its work, and a person does not set its status; only a new review round does.</summary>
    ClosedByReviewNotReopened,

    /// <summary>Every deliverable of a review is optional, or it has none.</summary>
    NoRequiredDeliverable,

    /// <summary>A review with several deliverables asked without a Review type names each of them.</summary>
    MissingDeliverableName,

    /// <summary>Two deliverables of a review have the same name, case ignored.</summary>
    DuplicateDeliverableName,

    /// <summary>The deliverable's name is longer than the limit.</summary>
    DeliverableNameTooLong,

    /// <summary>The review has no such deliverable.</summary>
    UnknownDeliverable,

    /// <summary>A deliverable someone answered stays on the review.</summary>
    DeliverableHasVerdicts,

    /// <summary>A deliverable sent back and not approved since does not become optional.</summary>
    DeliverableSentBack,

    /// <summary>The task no longer waits in an Intake.</summary>
    NotInIntake,

    /// <summary>Only the lead and Dispatchers of an Intake's team, or of a team above it, triage it.</summary>
    TriageNotAllowed,

    /// <summary>Only a member of an Intake's team claims from it, and only while the team allows claiming.</summary>
    ClaimNotAllowed,

    /// <summary>Nobody asked for the task, so there is no Requester to ask.</summary>
    NoRequester,

    /// <summary>The question, for the Requester or a decider, is empty.</summary>
    MissingQuestion,

    /// <summary>Declining a task says why.</summary>
    MissingDeclineReason,

    /// <summary>The reason for declining is longer than the limit.</summary>
    DeclineReasonTooLong,

    /// <summary>A task is not a duplicate of itself.</summary>
    MergeIntoItself,

    /// <summary>A Rejected task is not the one to keep of two duplicates.</summary>
    MergeIntoRejected,

    /// <summary>The task already waits in that team's Intake.</summary>
    AlreadyInThatIntake,

    /// <summary>A task is handed off to another team than the one it is assigned to.</summary>
    AlreadyInThatTeam,

    /// <summary>A closed task is not handed off.</summary>
    ClosedTaskNotHandedOff,

    /// <summary>A closed task is assigned only to a person of the team it is in, not to a team or to a person of another one, unless its team is retired.</summary>
    ClosedTaskNotSentToTeam,

    /// <summary>The question is longer than the limit.</summary>
    QuestionTooLong,

    /// <summary>The context of a Decision request is longer than the limit.</summary>
    DecisionContextTooLong,

    /// <summary>Every option has a name.</summary>
    MissingOptionName,

    /// <summary>A question has no options or at least two.</summary>
    SingleOption,

    /// <summary>An option's name is longer than the limit.</summary>
    OptionNameTooLong,

    /// <summary>An option's trade-off is longer than the limit.</summary>
    TradeOffTooLong,

    /// <summary>Two options of a Decision request have the same name, case ignored.</summary>
    DuplicateOption,

    /// <summary>A Decision request names who decides.</summary>
    MissingDecider,

    /// <summary>The Author of a Decision request is not its decider.</summary>
    AuthorCannotDecide,

    /// <summary>A Guest of the task's owning or assigning team does not decide on it.</summary>
    GuestCannotDecide,

    /// <summary>The task has no such Decision request.</summary>
    UnknownDecision,

    /// <summary>Only the person asked records the decision.</summary>
    NotTheDecider,

    /// <summary>The Decision request is decided, sent back or withdrawn.</summary>
    DecisionNotWaiting,

    /// <summary>The Decision request changed since the caller read it.</summary>
    DecisionChanged,

    /// <summary>Only a Decision request sent back for revision is asked again.</summary>
    DecisionNotSentBack,

    /// <summary>The Decision request is decided or withdrawn already.</summary>
    DecisionNotOpen,

    /// <summary>The round, or the field, offers no such option.</summary>
    UnknownOption,

    /// <summary>The outcome is none of those a decision has.</summary>
    UnknownDecisionOutcome,

    /// <summary>Writing an answer, asking for a revision and declining the proposal need words.</summary>
    MissingDecisionComment,

    /// <summary>The words of a decision are longer than the limit.</summary>
    DecisionCommentTooLong,

    /// <summary>An open required Decision request keeps the task from being completed.</summary>
    RequiredDecisionOpen,

    /// <summary>Only the owning team's lead, or the lead of a team above it, changes a project's review rules.</summary>
    ReviewRulesNotAllowed,

    /// <summary>The file is larger than the attachment size limit, or than one from someone without an account may be.</summary>
    AttachmentTooLarge,

    /// <summary>The caller reads no attachment with this id.</summary>
    UnknownAttachment,

    /// <summary>The file is no picture, and goes in a text that takes nothing else.</summary>
    TextTakesPicturesOnly,

    /// <summary>Only the author of a comment takes its attachments off.</summary>
    AttachmentChangeNotAllowed,

    /// <summary>A link has no address.</summary>
    MissingLink,

    /// <summary>The address of a link is longer than the limit.</summary>
    LinkTooLong,

    /// <summary>The address of a link is not an http or https address.</summary>
    InvalidLink,

    /// <summary>The title of a link is longer than the limit.</summary>
    AttachmentNameTooLong,

    /// <summary>A Deliverable with attachments is removed only once they are taken off.</summary>
    DeliverableHasAttachments,

    /// <summary>The work under review, its attachments, name or link, changed after the reviewer read it.</summary>
    ReviewedWorkChanged,

    /// <summary>The last attachment of a comment without words stays until the comment is deleted.</summary>
    LastInComment,

    /// <summary>No client is registered with this id.</summary>
    UnknownAgentClient,

    /// <summary>The client's metadata document cannot be read or is not one.</summary>
    UnreadableClientMetadata,

    /// <summary>The client did not register the address it asks Hasana to send the person back to.</summary>
    UnregisteredReturnAddress,

    /// <summary>A workspace admin blocked the client for everyone.</summary>
    BlockedAgentClient,

    /// <summary>The caller has no live connection with this id.</summary>
    UnknownAgentConnection,

    /// <summary>The sign-in provider answered with another account than the person approving an agent.</summary>
    AgentSignInMismatch,

    /// <summary>Someone else is signed in than the person whom the page that allows an agent named.</summary>
    AgentPersonChanged,

    /// <summary>The agent is connected as Read only, and the call changes something.</summary>
    AgentIsReadOnly,

    /// <summary>The agent is connected with less access than Read, change and review, and the call answers a review or a Decision request.</summary>
    AgentMayNotReview,

    /// <summary>The access level chosen for an agent is not one Hasana offers.</summary>
    UnknownAgentAccess,

    /// <summary>A closed task's dates are not changed.</summary>
    ClosedTaskDatesNotChanged,

    /// <summary>Only the Requester sets, changes or clears the Requested date once a Requester exists.</summary>
    RequestedDateNotAllowed,

    /// <summary>Only the assignee, or a lead or Dispatcher of the task's team or a team above, changes the Due date.</summary>
    DueDateNotAllowed,

    /// <summary>The Due date reason is not one of the organisation's presets.</summary>
    UnknownDueDateReasonPreset,

    /// <summary>The Due date reason text is longer than the limit.</summary>
    DueDateReasonTooLong,

    /// <summary>A Start date was set on a task with no Due date.</summary>
    StartDateNeedsDueDate,

    /// <summary>A Start date was set on a task waiting in a team's Intake, which holds none until a person takes it.</summary>
    StartDateNotInIntake,

    /// <summary>A Start date was set after the task's Due date.</summary>
    StartDateAfterDueDate,

    /// <summary>A dependency would make a task wait on itself, directly or through other tasks.</summary>
    DependencyCycle,

    /// <summary>A dependency would give a task more than 30 dependencies and dependents together.</summary>
    DependencyLimitReached,

    /// <summary>A task was related to itself, to its parent or to one of its subtasks, at any depth.</summary>
    RelatedToOwnSubtask,

    /// <summary>A task already has the most Related tasks, or the task to relate does.</summary>
    RelatedLimitReached,

    /// <summary>The caller may change neither of the two tasks to relate or unrelate.</summary>
    RelatedTaskChangeNotAllowed,

    /// <summary>The caller reads the task only through a task below it that they follow, which does not let them make themselves its Follower.</summary>
    FollowingNotAllowed,

    /// <summary>A Repeat was set on a task with no Due date to schedule from.</summary>
    RepeatNeedsDueDate,

    /// <summary>A Repeat was set on a task above or below a task that already repeats.</summary>
    RepeatAboveOrBelow,

    /// <summary>A Repeat was set on a task that is already closed.</summary>
    RepeatOnClosedTask,

    /// <summary>A weekly or custom weekly Repeat names no weekday.</summary>
    RepeatNeedsWeekdays,

    /// <summary>A Repeat's interval is not a whole number from 1 up to the most allowed.</summary>
    InvalidRepeatInterval,

    /// <summary>A Repeat's kind or unit is not one Hasana knows.</summary>
    UnknownRepeatKind,

    /// <summary>Only the team's lead or a lead of a team above may change its policies.</summary>
    TeamPolicyChangeNotAllowed,

    /// <summary>The triage target is not a whole number of working days, at least 1.</summary>
    InvalidTriageTarget,

    /// <summary>The reviewer or decider named is outside the Author's teams and not an allowed exception, or not a valid teammate.</summary>
    ReviewReviewerNotAllowed,

    /// <summary>A project rule requires this reviewer, so they cannot decline.</summary>
    RequiredReviewerCannotDecline,

    /// <summary>Only a lead or Dispatcher of the team, or of a team above it, routes its team reviews.</summary>
    ReviewRouteNotAllowed,

    /// <summary>The review or Decision request is not waiting on a team to route.</summary>
    NotTeamRouted,

    /// <summary>The person is already reviewing this deliverable.</summary>
    AlreadyReviewer,

    /// <summary>Only the task's Requester or creator, a lead or Dispatcher of its team or above, or a workspace admin deletes it.</summary>
    TaskDeleteNotAllowed,

    /// <summary>Only the lead of the owning team or above, or a workspace admin, deletes a project.</summary>
    ProjectDeleteNotAllowed,

    /// <summary>No deleted item has this kind and id.</summary>
    UnknownDeletedItem,

    /// <summary>The comment, task, project or project template the item belongs to is deleted too and has to be restored first.</summary>
    DeletedWithin,

    /// <summary>The search text is longer than a search takes.</summary>
    SearchTooLong,

    /// <summary>The task has no description change with this id.</summary>
    UnknownDescriptionChange,

    /// <summary>The draft was discarded, posted or sent since the caller last saw it.</summary>
    DraftGone,

    /// <summary>A task whose work was rejected is not marked Done until a new round is approved.</summary>
    RejectedWorkNotCompleted,

    /// <summary>The Review type is not one the task offers the caller.</summary>
    UnknownReviewType,

    /// <summary>The team already has a Review type of that name.</summary>
    DuplicateReviewTypeName,

    /// <summary>A Review type has no name.</summary>
    MissingReviewTypeName,

    /// <summary>A Review type's name is too long.</summary>
    ReviewTypeNameTooLong,

    /// <summary>The deliverable kind is not one the task offers, or the team has none such.</summary>
    UnknownDeliverableKind,

    /// <summary>The team already has a deliverable kind of that name.</summary>
    DuplicateDeliverableKindName,

    /// <summary>A deliverable kind has no name.</summary>
    MissingDeliverableKindName,

    /// <summary>A deliverable kind's name is too long.</summary>
    DeliverableKindNameTooLong,

    /// <summary>A deliverable kind's link host is not a host name.</summary>
    InvalidLinkHost,

    /// <summary>A deliverable kind is added carrying something a team may not add, such as a pull request.</summary>
    DeliverableKindNotAddable,

    /// <summary>The GitHub pull request kind is turned on while the workspace has no GitHub App.</summary>
    GitHubKindNeedsApp,

    /// <summary>A deliverable of a kind that carries a link has none.</summary>
    MissingDeliverableLink,

    /// <summary>The link of a deliverable is not an http or https address, or is too long.</summary>
    InvalidDeliverableLink,

    /// <summary>The link of a deliverable is not on the host its kind asks.</summary>
    DeliverableLinkWrongHost,

    /// <summary>A deliverable carries a link or a pull request address its kind does not carry.</summary>
    DeliverableKindCarriesOther,

    /// <summary>A verdict name is too long.</summary>
    VerdictNameTooLong,

    /// <summary>A Review type's due date is not a whole number of working days, at least 1.</summary>
    InvalidReviewDueDays,

    /// <summary>The Review type leaves Reject out.</summary>
    RejectNotOffered,

    /// <summary>The Review type names no kind or default reviewer Hasana knows.</summary>
    UnknownReviewKind,

    /// <summary>The Review type leaves declining the proposal out.</summary>
    DeclineNotOffered,

    /// <summary>The address is not that of a pull request on the connected GitHub server.</summary>
    InvalidPullRequestAddress,

    /// <summary>No GitHub App is connected.</summary>
    GitHubNotConnected,

    /// <summary>Hasana cannot read the pull request at the address: there is none, or the GitHub App may not read it.</summary>
    UnknownPullRequest,

    /// <summary>One request links more new pull requests than it takes.</summary>
    TooManyPullRequestsAsked,

    /// <summary>The person had GitHub read too many pull requests in a short time, to link them or submit them again.</summary>
    TooManyPullRequestReads,

    /// <summary>GitHub did not answer, or not in a form Hasana can read.</summary>
    GitHubUnreachable,

    /// <summary>GitHub does not accept the keys, or the code of the app it was asked to create.</summary>
    GitHubKeysRefused,

    /// <summary>The GitHub App was connected, replaced or disconnected while GitHub was asked about the one to connect.</summary>
    GitHubConnectionChanged,

    /// <summary>The GitHub server is not given as a bare web address, or answers with a redirect.</summary>
    InvalidGitHubAddress,

    /// <summary>The GitHub App's id is missing or not a number.</summary>
    MissingGitHubAppId,

    /// <summary>The GitHub App's private key is missing or too long.</summary>
    MissingGitHubPrivateKey,

    /// <summary>The GitHub App's webhook secret is missing or too long.</summary>
    MissingGitHubWebhookSecret,

    /// <summary>The GitHub organisation's name is too long.</summary>
    GitHubOrganisationTooLong,

    /// <summary>GitHub decides the pull request, so nobody is named to review it while GitHub can be read.</summary>
    GitHubDecidesReview,

    /// <summary>A brand colour is not written as <c>#rrggbb</c>.</summary>
    InvalidBrandColour,

    /// <summary>The light mode brand colour has too little contrast against the page.</summary>
    LowContrastBrandColour,

    /// <summary>The dark mode brand colour has too little contrast against the page.</summary>
    LowContrastDarkBrandColour,

    /// <summary>Only one of the two brand colours is set.</summary>
    IncompleteBrandColours,

    /// <summary>The logo is not a PNG or SVG picture.</summary>
    InvalidLogo,

    /// <summary>The logo is larger than a logo may be.</summary>
    LogoTooLarge,

    /// <summary>A dark logo is set without a main logo.</summary>
    DarkLogoWithoutLogo,

    /// <summary>No Asana token was pasted, or the text is too long to be one.</summary>
    MissingAsanaToken,

    /// <summary>Asana refused the token.</summary>
    AsanaTokenRefused,

    /// <summary>Asana did not answer, or asked to be left alone for a while.</summary>
    AsanaUnreachable,

    /// <summary>The token cannot see the Asana workspace.</summary>
    AsanaWorkspaceUnseen,

    /// <summary>The import has no token or no Asana workspace yet.</summary>
    AsanaNotReady,

    /// <summary>A crawl is running.</summary>
    CrawlRunning,

    /// <summary>Raw crawl data of another Asana workspace is still kept.</summary>
    RawCrawlHeld,

    /// <summary>The Asana project does not exist.</summary>
    UnknownAsanaProject,

    /// <summary>The Asana user does not exist.</summary>
    UnknownAsanaUser,

    /// <summary>The caller may not sign off or send back the project's row.</summary>
    NotMappingSigner,

    /// <summary>The project's row has no Hasana team yet.</summary>
    ProjectHasNoTeam,

    /// <summary>No Asana team of that name is without a Hasana team, or the Goal team row does not exist.</summary>
    UnknownAsanaTeam,

    /// <summary>A row sent back needs a note, at most as long as a note may be.</summary>
    MissingSendBackNote,

    /// <summary>The arrival is not one a user can arrive with.</summary>
    UnknownArrival,

    /// <summary>The Asana user has no email or joins a person who has one, so how they arrive cannot change.</summary>
    AsanaUserArrivalFixed,

    /// <summary>A load of the crawl into Hasana is running.</summary>
    ImportRunning,

    /// <summary>No crawl has finished, so there is nothing to load.</summary>
    CrawlNotFinished,

    /// <summary>A trial import is still in Hasana; remove it first.</summary>
    TrialLoaded,

    /// <summary>The workspace already has tasks, which a bulk import runs only without.</summary>
    WorkspaceHasTasks,

    /// <summary>A project the import would load has no Hasana team yet.</summary>
    ImportProjectsHaveNoTeam,

    /// <summary>No crawled project was picked to load.</summary>
    NoImportProjects,

    /// <summary>There is no trial import to remove.</summary>
    NoTrial,

    /// <summary>The import was closed, which ended it for good.</summary>
    ImportClosed,

    /// <summary>The bulk import has not run, so no project is imported later.</summary>
    BulkNotImported,

    /// <summary>The project is already in Hasana.</summary>
    ProjectImported,

    /// <summary>The filter is too large or not a filter.</summary>
    InvalidFilter,

    /// <summary>The page is not one that a default is saved for, or lacks the project or team it needs.</summary>
    InvalidSavedViewTarget,

    /// <summary>The layout or sort of a default is not one the pages offer.</summary>
    InvalidSavedViewSettings,

    /// <summary>The caller may not save the default of this page.</summary>
    SavedDefaultNotAllowed,

    /// <summary>A named view has no name or a name longer than the limit.</summary>
    InvalidViewName,

    /// <summary>Another view of the page has the name, whatever its letter case.</summary>
    ViewNameTaken,

    /// <summary>The view is gone, or is not one of the page.</summary>
    UnknownNamedView,

    /// <summary>The cursor an agent sent for the next page of a list is not one the list gave.</summary>
    InvalidAgentPage,

    /// <summary>The content an agent sent for a file is not valid Base64, or the file has no name.</summary>
    InvalidAgentFile,

    /// <summary>An agent listed tasks with neither a project nor a search query to list them by.</summary>
    AgentListNeedsProjectOrQuery,

    /// <summary>An agent listed Rules without naming either a project or a team, or naming both.</summary>
    AgentRulesNeedProjectOrTeam,

    /// <summary>An agent asked to hand a task to another team, which an agent may not do.</summary>
    AgentHandOffNotAllowed,

    /// <summary>A saved search has no name or a name longer than the limit.</summary>
    InvalidSavedSearchName,

    /// <summary>No saved search of the caller has this id.</summary>
    UnknownSavedSearch,

    /// <summary>An agent asked to read or change saved searches, which only people keep.</summary>
    SavedSearchNotForAgents,

    /// <summary>The search to save has no words, no filter and no scope.</summary>
    EmptySavedSearch,

    /// <summary>A Weekly capacity is not a number from 0, or a task count is not a whole number, or the task count default was cleared.</summary>
    InvalidWeeklyCapacity,

    /// <summary>The measure is not task count or the name of a Number or Duration custom field in the workspace.</summary>
    UnknownWeeklyCapacityMeasure,

    /// <summary>Only a workspace admin or a lead of a team the member is in may override a member's Weekly capacity.</summary>
    WeeklyCapacityChangeNotAllowed,

    /// <summary>The person to name Project owner does not work on the owning team's projects.</summary>
    ProjectOwnerNotInTeam,

    /// <summary>The person to give a Project role may not read the project.</summary>
    ProjectRolePersonCannotRead,

    /// <summary>A Project role has no label.</summary>
    MissingProjectRole,

    /// <summary>The label of a Project role, or the name of a Template role, is too long.</summary>
    ProjectRoleTooLong,

    /// <summary>No Status update the caller may read has that id.</summary>
    UnknownStatusUpdate,

    /// <summary>Only a Delivery project posts Status updates.</summary>
    StatusUpdateNeedsDeliveryProject,

    /// <summary>A Status update needs one of its values.</summary>
    MissingStatusUpdateValue,

    UnknownStatusUpdateValue,

    MissingStatusUpdateTitle,

    StatusUpdateTitleTooLong,

    /// <summary>A part of a Status update is too long.</summary>
    StatusUpdateTextTooLong,

    /// <summary>The Status update changed since the caller last saw it.</summary>
    StatusUpdateChanged,

    /// <summary>A comment names one task or one Status update, and one on a Status update brings no files or links.</summary>
    InvalidCommentPlace,

    /// <summary>No Date change can still be undone under this token.</summary>
    DateUndoExpired,

    /// <summary>A date the Date change to undo changed has changed since.</summary>
    UndoDatesChangedSince,

    /// <summary>Someone else made the Date change under this token.</summary>
    DateUndoNotYours,

    /// <summary>No change can still be undone under this token.</summary>
    UndoExpired,

    /// <summary>Someone else made the change under this token.</summary>
    UndoNotYours,

    /// <summary>Something the change would put back has changed since, so it cannot be undone.</summary>
    UndoChangedSince,

    /// <summary>Only members of the team or a team above and workspace admins may open a team's Workload.</summary>
    WorkloadNotAllowed,

    /// <summary>A Workload was asked for no weeks, too many weeks or a date out of range.</summary>
    InvalidWorkloadRange,

    /// <summary>Work outside a Workload's view, or a task the caller may not read, moves only from its own task.</summary>
    OtherWorkNotMoved,

    /// <summary>A Workload move takes a task's dates further than <see cref="WorkloadMoveForm.MAX_DAYS" /> days.</summary>
    WorkloadMoveTooFar,

    /// <summary>A project completes only while its latest Status update is a Complete one.</summary>
    ProjectCompletionNeedsCompleteUpdate,

    /// <summary>A Recorded decision needs what was decided.</summary>
    MissingRecordedDecisionWhat,

    /// <summary>What a Recorded decision decided is longer than a line holds or holds a line break.</summary>
    InvalidRecordedDecisionWhat,

    RecordedDecisionWhyTooLong,

    /// <summary>A Recorded decision needs the date it was decided.</summary>
    MissingDecidedOn,

    /// <summary>A Recorded decision cannot be dated after today.</summary>
    DecidedOnInFuture,

    /// <summary>A Recorded decision names more people who decided, or links more tasks, than it holds.</summary>
    TooManyRecordedDecisionLinks,

    UnknownRecordedDecision,

    /// <summary>The Recorded decision changed since the caller last saw it.</summary>
    RecordedDecisionChanged,

    /// <summary>A decision to supersede is not a Recorded decision or decided Decision of the project that the caller may read, or is the decision itself.</summary>
    UnknownSupersededDecision,

    /// <summary>A decision to supersede is withdrawn or superseded already.</summary>
    SupersededDecisionNotStanding,

    /// <summary>A Recorded decision cannot supersede a decision that supersedes it, directly or along a chain.</summary>
    SupersedingLoop,

    /// <summary>A date change or dependency would shift more tasks, or follow more dependencies in a row, than a shift reaches.</summary>
    TooManyDependentsToShift,

    /// <summary>A project's start date was set after its Target finish.</summary>
    ProjectStartAfterTargetFinish,

    /// <summary>Only a Delivery project has a start date and Target finish.</summary>
    ProjectDatesNeedDeliveryProject,

    /// <summary>The portfolio name is empty, longer than the limit or holds a control character.</summary>
    MissingPortfolioName,

    /// <summary>No portfolio the caller may read has this id.</summary>
    UnknownPortfolio,

    /// <summary>Only a team's lead, or the lead of a team above it, creates portfolios for the team.</summary>
    PortfolioCreationNotAllowed,

    /// <summary>Only people who work on the owning team's projects change its portfolios.</summary>
    PortfolioChangeNotAllowed,

    /// <summary>Only the owning team's lead, the lead of a team above it, or a workspace admin deletes a portfolio.</summary>
    PortfolioDeleteNotAllowed,

    /// <summary>Only a Delivery project owns Milestones: a task owned by a Backlog cannot be marked one, nor a Milestone come to be owned by one.</summary>
    MilestoneNeedsDeliveryProject,

    /// <summary>A Milestone has a plain date and no Start date.</summary>
    StartDateNotOnMilestone,

    /// <summary>An Access request names neither a project, a portfolio nor a goal.</summary>
    UnknownAccessItemKind,

    /// <summary>The caller may read the item already.</summary>
    AccessNotNeeded,

    /// <summary>The caller's earlier Access request for the item is still open.</summary>
    AccessRequestAlreadyOpen,

    /// <summary>No Access request the caller is asked to answer has this id.</summary>
    UnknownAccessRequest,

    /// <summary>The Access request was answered already or closed by itself.</summary>
    AccessRequestClosed,

    /// <summary>A portfolio would list itself, directly or through the portfolios nested in it.</summary>
    PortfolioCycle,

    /// <summary>A Workload is opened on something other than a team or a portfolio.</summary>
    UnknownWorkloadScope,

    /// <summary>The column is not one a portfolio's table has.</summary>
    UnknownPortfolioColumn,

    /// <summary>The portfolio does not list the item, or the caller may not read it.</summary>
    PortfolioItemNotListed,

    /// <summary>The project template's name is empty, longer than the limit or holds a control character.</summary>
    MissingProjectTemplateName,

    /// <summary>No project template the caller may use has this id.</summary>
    UnknownProjectTemplate,

    /// <summary>Only whoever works on the owning team's projects makes, changes and deletes its project templates.</summary>
    ProjectTemplateChangeNotAllowed,

    /// <summary>The project template was saved since the caller last read it.</summary>
    ProjectTemplateSavedMeanwhile,

    /// <summary>A portfolio the import would load has no Hasana team: teams tie for it or none of its projects goes to one, and no workspace admin chose one.</summary>
    ImportPortfoliosHaveNoTeam,

    /// <summary>No Form has this id, or the caller may not read the project of the Form they would change.</summary>
    UnknownForm,

    /// <summary>Only the lead and Dispatchers of the team that owns the project, and those of teams above it, make, change, open, close, offer and delete its Forms, and no agent does.</summary>
    FormChangeNotAllowed,

    /// <summary>The Form sends to another team's Intake or to nobody, so its team cannot offer it.</summary>
    FormNotOfferable,

    /// <summary>The Form is closed or deleted, or its project is completed, archived or deleted, so it takes no answers.</summary>
    FormClosed,

    /// <summary>The Form was changed after the answers were given to it.</summary>
    FormChanged,

    /// <summary>The Form's name is empty, longer than the limit or holds a control character.</summary>
    MissingFormName,

    /// <summary>The text above a Form's questions is longer than the limit.</summary>
    FormIntroductionTooLong,

    /// <summary>A Form's text for after sending is longer than the limit.</summary>
    AfterSendingTooLong,

    /// <summary>The project has as many Forms as a project may.</summary>
    TooManyForms,

    /// <summary>The Form has more questions than a Form may.</summary>
    TooManyFormQuestions,

    /// <summary>
    ///     A Form's questions are not one required short text for the task's name, unless the name is built from answers, at most one date for the Requested date, at most one that picks the section and others of a known kind, one has
    ///     limits or options its kind does not or fills what its kind cannot, or a part of the name is no answer a name can hold.
    /// </summary>
    InvalidFormQuestions,

    /// <summary>A choice question of a Form has no options, one without words or with too many, or two with the same words.</summary>
    InvalidFormOptions,

    /// <summary>A choice question of a Form has more options than a question may.</summary>
    TooManyFormOptions,

    /// <summary>A yes or no question of a Form fills a Dropdown field without naming an option of it for each answer.</summary>
    MissingFieldOption,

    /// <summary>A question's smallest number is over its largest, or no whole number lies between them.</summary>
    InvalidNumberLimits,

    /// <summary>The most characters a question takes is under one or more than its kind has room for.</summary>
    InvalidCharacterLimit,

    /// <summary>A question that depends on an earlier one names no answer to show for.</summary>
    MissingCondition,

    /// <summary>A question depends on answers that are not all options of one question asked before it.</summary>
    InvalidCondition,

    /// <summary>A Form's question or heading has no words, or more than the limit.</summary>
    MissingQuestionLabel,

    /// <summary>The help text of a Form's question is longer than the limit.</summary>
    QuestionHelpTooLong,

    /// <summary>A required question of a Form has no answer.</summary>
    MissingAnswer,

    /// <summary>The answer to a question of a Form is longer than the limit.</summary>
    AnswerTooLong,

    /// <summary>The answers to a Form are longer together than a task's description may be.</summary>
    AnswersTooLong,

    /// <summary>An answer is of another kind than its question, picks an option the question does not offer or more than it takes, is one of two to the same question, or answers a question the Form does not have.</summary>
    UnreadableAnswer,

    /// <summary>The number answering a question of a Form is under its smallest or over its largest.</summary>
    AnswerOutOfRange,

    /// <summary>The number answering a question of a Form that takes whole numbers only has a fraction.</summary>
    AnswerNotWhole,

    /// <summary>An answer to a Form has more files and links than an answer may.</summary>
    TooManyAnswerFiles,

    /// <summary>Files for an answer to a Form are still being uploaded.</summary>
    FilesStillUploading,

    /// <summary>A file in an answer to a Form is not one the sender uploaded for it, or was dropped after waiting too long.</summary>
    AnswerFileGone,

    /// <summary>A Form's answer asks for the task before today.</summary>
    RequestedDateInPast,

    /// <summary>A goal has no name or a name longer than the limit.</summary>
    MissingGoalName,

    /// <summary>No goal has this id.</summary>
    UnknownGoal,

    /// <summary>The caller does not lead the team the goal is for or a team above it, or for an Organisation goal is neither a workspace admin nor a lead of a team with none above.</summary>
    GoalCreationNotAllowed,

    /// <summary>The caller does not work on the projects of the goal's team, or for an Organisation goal is neither a workspace admin nor a lead of a team with none above.</summary>
    GoalChangeNotAllowed,

    /// <summary>A team's goal is deleted by its lead, a lead above or a workspace admin, an Organisation goal by a workspace admin or a lead of a team with none above.</summary>
    GoalDeleteNotAllowed,

    /// <summary>The person to name Goal owner does not work on the projects of the goal's team, or for an Organisation goal is neither a workspace admin nor more than a guest of a team.</summary>
    GoalOwnerNotEligible,

    /// <summary>A Goal period is missing, ends before it starts, or is no year, half or quarter of a goal year as the organisation starts it.</summary>
    InvalidGoalPeriod,

    /// <summary>An agent asked to make or change a goal, which only people do.</summary>
    GoalChangeNotForAgents,

    /// <summary>The goals asked for belong to nothing goals are listed by.</summary>
    UnknownGoalScope,

    /// <summary>A Decision comes neither from a Decision request nor from a record.</summary>
    UnknownDecisionOrigin,

    /// <summary>The month a goal year starts is not one of the twelve.</summary>
    InvalidGoalYearStartMonth,

    /// <summary>What is to be connected to a goal is no goal, project or portfolio.</summary>
    UnknownGoalItemKind,

    /// <summary>A goal would sit under itself, directly or through the goals under it.</summary>
    GoalCycle,

    /// <summary>A goal would sit under itself and every circle that would close passes a goal the caller may not read.</summary>
    GoalNotConnectable,

    /// <summary>The item to reweight is not connected to the goal.</summary>
    GoalItemNotConnected,

    /// <summary>The weight of a connected item is not a whole number from 1 to 100.</summary>
    InvalidGoalWeight,

    /// <summary>The way to measure a goal is none of those there are.</summary>
    UnknownGoalMeasure,

    /// <summary>A goal measured by a number has no unit or one longer than the limit.</summary>
    InvalidGoalUnit,

    /// <summary>A starting value, target or value of a goal is missing, too large or has too many decimals.</summary>
    InvalidGoalNumber,

    /// <summary>The target of a goal is its starting value.</summary>
    GoalTargetIsStart,

    /// <summary>How a goal is measured has changed since the caller saw it.</summary>
    GoalMeasureChanged,

    /// <summary>The caller may not change the goal, nor own it as an Organisation goal.</summary>
    GoalValueNotAllowed,

    /// <summary>The goal has no value with this id.</summary>
    UnknownGoalValue,

    /// <summary>The caller may not change the goal, nor own it as an Organisation goal, so they post, edit and delete none of its Status updates.</summary>
    GoalStatusUpdateNotAllowed,

    /// <summary>The goal is closed: it takes no new Status update, and its measure, value, connections and weights stand still.</summary>
    GoalClosed,

    /// <summary>The status is one a goal closes with, which only closing the goal gives.</summary>
    GoalStatusNotOpen,

    /// <summary>The status is not one a goal closes with.</summary>
    GoalStatusNotClosing,

    /// <summary>A Report's own dates are missing, out of order, out of range or too far apart.</summary>
    InvalidReportPeriod,

    /// <summary>A Task template has no name or a name longer than the limit.</summary>
    MissingTaskTemplateName,

    /// <summary>No Task template has this id, or the caller may not read its project.</summary>
    UnknownTaskTemplate,

    /// <summary>An agent asked to make, change or delete a Task template, which only people do.</summary>
    TaskTemplateChangeNotForAgents,

    /// <summary>Someone saved the Task template after the caller read it.</summary>
    TaskTemplateSavedMeanwhile,

    /// <summary>The project holds as many Task templates as it may.</summary>
    TooManyTaskTemplates,

    /// <summary>The Task template holds more subtasks than it may.</summary>
    TooManyTemplateSubtasks,

    /// <summary>The tasks of a Task template are not one task followed by its subtasks, each under one before it, or a dependency is not between two of its subtasks.</summary>
    InvalidTemplateTasks,

    /// <summary>A date of a Task template is not a whole number of Working days from 0 to the limit.</summary>
    InvalidTemplateDays,

    /// <summary>The assignee of a task in a Task template is not a person with their team, a team alone, whoever uses the template or nobody.</summary>
    InvalidTemplateAssignee,

    /// <summary>There is no such Widget.</summary>
    UnknownWidget,

    /// <summary>The Widget is not on the caller's Home page.</summary>
    WidgetNotOnHomePage,

    /// <summary>The Home page was changed after the reset that is to be undone.</summary>
    HomePageChangedSince,

    /// <summary>No Rule has this id, or the caller may not read the project of the Rule they would change, or it is of another person's My Tasks, which no agent of that person's reads either.</summary>
    UnknownRule,

    /// <summary>Only whoever works on the owning team's projects makes, changes, orders, switches and deletes a project's Rules, only the team's lead and Dispatchers and those above do so with its Intake's, and no agent does.</summary>
    RuleChangeNotAllowed,

    /// <summary>The Rule's name is empty, longer than the limit or holds a control character.</summary>
    MissingRuleName,

    /// <summary>The Rule misses its trigger, an action or something one of them names, names more than its trigger needs, or names a status no Rule sets.</summary>
    IncompleteRule,

    /// <summary>The project, Intake or person has as many Rules as one may.</summary>
    TooManyRules,

    /// <summary>What the Rule belongs to, a project, an Intake or a person, can have no Rule with this trigger or action.</summary>
    RuleStepNotAllowed,

    /// <summary>The Rule has more actions than a Rule may.</summary>
    TooManyRuleActions,

    /// <summary>A set of Branches of the Rule has more than one may.</summary>
    TooManyRuleBranches,

    /// <summary>The Rule has Branches within one another deeper than they may go.</summary>
    RuleBranchesTooDeep,

    /// <summary>The task's dates are no longer the ones the caller moved it from.</summary>
    DatesChanged,

    /// <summary>Only tasks, comments on tasks and Status updates are liked.</summary>
    UnknownLikedKind,

    /// <summary>Only members of the team or a team above, guests aside, and workspace admins may open a team's Report.</summary>
    ReportNotAllowed,

    /// <summary>An Activity grid was asked for on something that has none, or for a year not over yet or a day still to come.</summary>
    InvalidActivityGrid,

    /// <summary>No Push device of the caller has this id.</summary>
    UnknownPushDevice,

    /// <summary>The address is not an https address of a push service this install sends to.</summary>
    UnknownPushService,

    /// <summary>The keys a browser gave are not ones a message can be encrypted for.</summary>
    InvalidPushKeys,

    /// <summary>Whoever runs the install has not set its https address or its secret key, both of which push needs.</summary>
    PushNotSetUp,

    /// <summary>A workspace admin turned push off for everyone.</summary>
    PushTurnedOff,

    /// <summary>There is no such topic to choose for a Notice channel.</summary>
    UnknownNoticeTopic,

    /// <summary>The Reminder hour is not an hour of the day, from 0 to 23.</summary>
    InvalidReminderHour,

    /// <summary>The person keeps as many My Tasks sections as a person may.</summary>
    TooManyMyTaskSections,

    /// <summary>The attachment is not a Wizard round on a task itself.</summary>
    NotWizardRound,

    /// <summary>The round does not ask the question, or the question does not offer the answer.</summary>
    InvalidWizardAnswer,

    /// <summary>An answer in a person's own words, or a note on one, is over the limit.</summary>
    WizardAnswerTooLong,

    /// <summary>Only whoever finished an answers file and workspace admins take it off.</summary>
    WizardAnswersRemovalNotAllowed,

    /// <summary>The Wizard round is closed, or its task is.</summary>
    WizardRoundClosed,

    /// <summary>An agent's file is no Wizard round; what is wrong with it is told beside the reason.</summary>
    WrongWizardRound,

    /// <summary>An agent answers a question of a Wizard round that its person answered or put a note on, or changes an answer of a set that was finished.</summary>
    WizardAnswerNotOpen,

    /// <summary>An agent's change to its own answer of a Wizard round would close a follow-up that its person answered or put a note on.</summary>
    WizardFollowUpAnswered,

    /// <summary>The file waits for a malware scan, or one found malware in it or could not check it.</summary>
    AttachmentBlocked,

    /// <summary>More people are named, or taken away, than one change of who answers a Wizard round holds.</summary>
    TooManyPeopleAsked,

    /// <summary>Some task of the Selection refuses the change, so none was changed.</summary>
    SelectionRefused,

    /// <summary>More tasks, or rows of the Inbox, are named than a Selection holds.</summary>
    TooManySelected,

    /// <summary>No project of the task that the caller may read lists the tag.</summary>
    TagNotOffered,

    /// <summary>The person could only be suggested for the task, not assigned at once with the others of a Selection.</summary>
    AssigneeOnlySuggested,

    /// <summary>The task is in the project only through a task above it, with no place of its own there.</summary>
    InheritsProject,

    /// <summary>The task is not on the caller's My Tasks.</summary>
    NotOnMyTasks,

    /// <summary>Nothing was chosen for the tasks of a Selection to get, and they were not asked to be cleared of it either.</summary>
    MissingValue,

    /// <summary>Someone saved the Rule after the caller opened it.</summary>
    RuleSavedMeanwhile,

    /// <summary>A condition of the Rule that the caller may not see stands among others than it was saved with, or its Branch is gone.</summary>
    RuleHiddenConditionLost,

    /// <summary>The date that started the Rule was moved, cleared or paused while the Rule ran, or its task was closed or left the project.</summary>
    RuleDateMoved,

    /// <summary>The Rule was switched off while it ran.</summary>
    RuleSwitchedOff,

    /// <summary>What the Rule does was saved again while it ran.</summary>
    RuleChanged,

    /// <summary>The Rule's project was completed while the Rule ran.</summary>
    RuleProjectCompleted,

    /// <summary>The person whose My Tasks the Rule is of was deactivated while the Rule ran.</summary>
    RulePersonDeactivated,

    /// <summary>The run did not come to the action, or not yet.</summary>
    RuleActionNotReached,

    /// <summary>A call carries more bytes than the server takes for it.</summary>
    TooMuchSent,

    /// <summary>A list in an agent's call holds more entries than one call takes.</summary>
    AgentListTooLong,

    /// <summary>An agent's call names neither one task nor a list of tasks, or both.</summary>
    AgentTasksUnclear,

    /// <summary>An agent asks a change of several tasks that only one task at a time takes.</summary>
    AgentChangeForOneTaskOnly,

    /// <summary>An agent uses a template and also asks for something the template sets.</summary>
    AgentPartNotWithTemplate,

    /// <summary>The person's password was reset or changed, or their authenticator code added or removed, since the session started, so it ends at its next re-check.</summary>
    SessionEndedBySecurityChange,

    /// <summary>The provider's groups are the Team source, so the person signs in through the provider and not with their password.</summary>
    ProviderSignInNeeded,

    /// <summary>A comment that a Rule adds is longer than one may be.</summary>
    RuleCommentTooLong,

    /// <summary>The Rule's comment mentions people by what they are to the task, the task has none of them, and it shows no words of its own.</summary>
    RuleNobodyToMention,

    /// <summary>None of those the Rule makes follow the task is there, active and following or free to be added.</summary>
    RuleNobodyToFollow,

    /// <summary>The project a Rule adds a task to or makes one in belongs to another team than the Rule's own.</summary>
    RuleProjectOfOtherTeam,

    /// <summary>The Rule counts from a date that the task does not have.</summary>
    RuleDateMissing,

    /// <summary>A Form is open to nobody, to the organisation or to anyone.</summary>
    UnknownFormAudience,

    /// <summary>The organisation does not let Forms be opened to anyone.</summary>
    PublicFormsOff,

    /// <summary>A Form open to anyone sends to the Intake of the team that owns its project, or to nobody.</summary>
    PublicFormTargetNotAllowed,

    /// <summary>Only people signed in may send the Form.</summary>
    FormNeedsSignIn,

    /// <summary>What was sent from outside through a Form did not pass the checks for robots.</summary>
    SendingNotChecked,

    /// <summary>Too much was asked or sent from one internet connection without an account.</summary>
    TooManyFromConnection,

    /// <summary>The Form took as many requests from outside today as it takes in a day.</summary>
    FormFullToday,

    /// <summary>The person, or their agents, sent the same Form as many times within an hour as one person may.</summary>
    FormSentTooOften,

    /// <summary>There is no such celebration to give as an Appreciation.</summary>
    UnknownCelebration,

    /// <summary>A task's assignee gives it no Appreciation and changes none.</summary>
    AppreciationByAssignee,

    /// <summary>The person has given the task an Appreciation already.</summary>
    AlreadyAppreciated,

    /// <summary>Only a task closed as Done or Approved takes a new Appreciation.</summary>
    TaskNotAppreciable,

    /// <summary>The person has given the task no Appreciation to change.</summary>
    UnknownAppreciation,

    /// <summary>No project was picked for a task to go in.</summary>
    MissingProject,

    /// <summary>No project was picked for the copy of a Task template.</summary>
    MissingTemplateProject,

    /// <summary>The email invited is that of a person who joined through a sign-in provider and has no password, and the workspace admin has not confirmed that the invite is for them.</summary>
    InviteNotConfirmed,

    /// <summary>The person the workspace admin confirmed an invite for no longer has its email.</summary>
    InvitedPersonChanged,

    /// <summary>A goal the import would load belongs to an Asana team whose Goal team row has no Hasana team.</summary>
    ImportGoalTeamsHaveNoTeam,

    /// <summary>The team does not offer the Form, so it is not filled in on a task the team is assigned.</summary>
    FormNotOffered,

    /// <summary>More people can read the task once it is listed in the Form's project, and the sender has not confirmed that.</summary>
    MoreReadersNotConfirmed,

    /// <summary>A Milestone waits in no Intake, so no Form is filled in on it.</summary>
    MilestoneNotForIntake,

    /// <summary>The answers to a Form do not fit in the task's description below what it says already.</summary>
    NoRoomForAnswers,

    /// <summary>No site key was given for Cloudflare Turnstile.</summary>
    MissingTurnstileSiteKey,

    /// <summary>No secret key was given for Cloudflare Turnstile.</summary>
    MissingTurnstileSecret,

    /// <summary>Cloudflare does not know the secret key given for Turnstile.</summary>
    TurnstileKeysRefused,

    /// <summary>Someone without an account sent a Public form without passing the check of Cloudflare Turnstile.</summary>
    RobotCheckNotPassed,

    /// <summary>Cloudflare Turnstile cannot check whoever sends a Public form without an account now.</summary>
    RobotCheckUnreachable,

    /// <summary>The install has no malware scanner, and so takes no files from people without an account.</summary>
    OutsideFilesNotTaken,

    /// <summary>Someone without an account sends more files with one Public form than it takes.</summary>
    TooManyOutsideFiles,

    /// <summary>Cloudflare does not accept the site key given for Turnstile on the host Hasana is open at.</summary>
    TurnstileSiteKeyRefused,

    /// <summary>A Template role has no name.</summary>
    MissingTemplateRole,

    /// <summary>Two Template roles of a project template share a name.</summary>
    DuplicateTemplateRole,

    /// <summary>The project template has no Template role with this id, or the role is named where no template is.</summary>
    UnknownTemplateRole,

    /// <summary>A Template role was filled twice, with both a person and a team, or with a person who is not active or a team there is not.</summary>
    InvalidTemplateRoleFill,

    /// <summary>No Form or Rule of a project template the caller may use has this id.</summary>
    UnknownTemplatePart,

    /// <summary>Someone saved the Form or Rule of the project template after the caller opened it.</summary>
    TemplatePartSavedMeanwhile,

    /// <summary>The team takes a task from the caller only through one of its Offered forms.</summary>
    FormRequired,

    /// <summary>The team takes a task from the caller only through one of its Offered forms, which are filled in for one task at a time and not for a Selection.</summary>
    FormRequiredOneByOne,

    /// <summary>The Milestone would become a task in the Intake of a team that takes tasks from the caller only through one of its Offered forms.</summary>
    FormRequiredForMilestone,

    /// <summary>There is no such Notice channel to choose for.</summary>
    UnknownNoticeChannel,

    /// <summary>No bot token was given for Slack.</summary>
    MissingSlackToken,

    /// <summary>No client ID was given for Slack.</summary>
    MissingSlackClientId,

    /// <summary>No client secret was given for Slack.</summary>
    MissingSlackClientSecret,

    /// <summary>Slack does not accept the bot token given.</summary>
    SlackTokenRefused,

    /// <summary>The token given for Slack is a person's, not a bot's.</summary>
    NotSlackBotToken,

    /// <summary>Slack does not accept the client ID and secret given.</summary>
    SlackClientRefused,

    /// <summary>Slack could not be reached, or gave no clear answer.</summary>
    SlackUnreachable,

    /// <summary>The install has no https address, which Slack needs.</summary>
    SlackNeedsHttps,

    /// <summary>The organisation has no connection to Slack.</summary>
    SlackNotConnected,

    /// <summary>Slack refuses the organisation's connection.</summary>
    SlackNotWorking,

    /// <summary>A workspace admin turned Slack messages off for everyone.</summary>
    SlackTurnedOff,

    /// <summary>A sign-in with Slack is not the caller's, too old, or not confirmed by Slack.</summary>
    SlackSignInFailed,

    /// <summary>The caller signed in to another Slack workspace than the connected one.</summary>
    OtherSlackWorkspace,

    /// <summary>Another person has the Slack account, by their Slack link or a tie.</summary>
    SlackAccountTaken,

    /// <summary>More tasks are named than are added at once.</summary>
    TooManyTaskLines,

    /// <summary>One of the names of several new tasks is empty or longer than the limit.</summary>
    InvalidTaskLine,

    /// <summary>Someone saved the Form after the caller opened it.</summary>
    FormSavedMeanwhile,

    /// <summary>The caller keeps no Private note with this id.</summary>
    UnknownPrivateNote,

    /// <summary>The caller keeps the most Private notes there may be.</summary>
    TooManyPrivateNotes,

    /// <summary>The title of a Private note is too long.</summary>
    PrivateNoteTitleTooLong,

    /// <summary>The text of a Private note is too long.</summary>
    PrivateNoteTextTooLong,

    /// <summary>The Private note to be made a task holds words or files that are not saved.</summary>
    PrivateNoteNotSaved,

    /// <summary>A search names no number of a Report, or one the reader's Report does not show, such as that of a reviewer whose figures they may not see.</summary>
    ReportNumberNotShown,

    /// <summary>An Agent asked for the tasks behind a number of a Report.</summary>
    ReportNotForAgents,

    /// <summary>The team has or had something that keeps it from being deleted.</summary>
    TeamNotEmpty,

    /// <summary>The team has something open that keeps it from being retired.</summary>
    TeamHasOpenWork,

    /// <summary>The team is retired and takes no work.</summary>
    TeamRetired,

    /// <summary>The team is under a retired one, which has to be brought back first.</summary>
    ParentTeamRetired,

    /// <summary>The device has no connection to Hasana.</summary>
    NoConnection,

    /// <summary>Someone else changed the description after the text sent for it was written.</summary>
    DescriptionChangedMeanwhile,

    /// <summary>A device asked about more copied items than there may be.</summary>
    TooManyCopiedItems,

    /// <summary>The task has more subtasks than are duplicated with it.</summary>
    TooManySubtasksToDuplicate,

    /// <summary>The task moved to another place while it was being duplicated.</summary>
    TaskChangedMeanwhile,

    /// <summary>The person has as many unsent files as one may have, or as large ones together.</summary>
    TooManyUnsentFiles,

    /// <summary>A comment, or a draft of one, holds more files and links than one may.</summary>
    TooManyCommentAttachments,

    /// <summary>The project has as many Custom fields as one may, those off its list counted.</summary>
    TooManyCustomFields,

    /// <summary>A Dropdown has more options than one may.</summary>
    TooManyFieldOptions,

    /// <summary>The project template has more Custom fields than one may.</summary>
    TooManyTemplateFields,

    /// <summary>The file is no picture Hasana can read.</summary>
    InvalidPersonPicture,

    /// <summary>The file is an SVG, which no Person picture may be.</summary>
    SvgPersonPicture,

    /// <summary>The file is larger than one for a Person picture may be.</summary>
    PersonPictureTooLarge,

    /// <summary>The person has no Person picture from the source they picked.</summary>
    UnknownPersonPicture,

    /// <summary>A task that waits in an Intake is given to a person without naming a Due date, by an agent or when it has neither a Due date nor a Requested date.</summary>
    IntakeAssignmentNeedsDueDate,

    /// <summary>An agent names a Due date for a task it does not assign out of an Intake.</summary>
    AgentDueDateOnlyFromIntake,

    /// <summary>An agent hands an Expected deliverable over as more than one thing.</summary>
    AgentHandOverUnclear,

    /// <summary>An agent asks to archive an Inbox item that waits for its person's own answer.</summary>
    InboxItemWaitsForAnswer,

    /// <summary>An agent neither answers a question of a Wizard round nor finishes it.</summary>
    NoWizardAnswers,

    /// <summary>The person invited is deactivated, and has to be reactivated instead.</summary>
    InvitedPersonDeactivated,

    /// <summary>A change of a project takes the Project role or required review of people the caller did not confirm.</summary>
    StandingLossNotConfirmed,

    /// <summary>The person is the only active workspace admin, so the role stays with them.</summary>
    LastWorkspaceAdmin,

    /// <summary>No sign-in provider is connected and no other active workspace admin has a password, so the person stays an active workspace admin.</summary>
    LastAdminWithPassword,

    /// <summary>The provider's groups are the Team source and decide who is a workspace admin, so Hasana does not change it.</summary>
    WorkspaceAdminsFollowProvider,

    /// <summary>The person has not joined yet, so they cannot be made a workspace admin.</summary>
    PersonNotJoined,

    /// <summary>A workspace admin removes their own authenticator code where they set it up, not in the list of people.</summary>
    CannotRemoveOwnAuthenticatorCode,

    /// <summary>Someone asked to review or decide is deactivated.</summary>
    AskedPersonDeactivated,

    /// <summary>A date newly chosen for a verdict or decision to be wanted by is before today.</summary>
    AnswerDueInPast,

    /// <summary>Someone else changed an organisation setting after the admin who changes it too had read it.</summary>
    OrganisationSettingChangedMeanwhile,

    /// <summary>A change of the organisation settings does not say, or says only in part, what the settings were when the admin read them.</summary>
    IncompleteSettingsBefore,

    /// <summary>A reviewer changes a verdict but has given none on the round that still stands.</summary>
    NoVerdictToChange,

    /// <summary>A reviewer changes a verdict to the one they gave.</summary>
    SameVerdict,

    /// <summary>A reviewer changes a verdict on a round that was followed by another.</summary>
    VerdictChangeAfterNewRound,

    /// <summary>A reviewer changes a verdict since which a person set the task's status by hand.</summary>
    VerdictChangeAfterStatusSet,

    /// <summary>A reviewer changes a verdict since which the next copy of the repeating task was made.</summary>
    VerdictChangeAfterNextCopy,

    /// <summary>A reviewer changes an approval that gave the task back to the person who handed it off.</summary>
    VerdictChangeAfterReturn,

    /// <summary>Daily checks are not turned on.</summary>
    DailyChecksOff,

    /// <summary>No Slack channel was picked for a Daily check.</summary>
    MissingSlackChannel,

    /// <summary>Slack does not show the app the channel picked, or it was archived.</summary>
    UnknownSlackChannel,

    /// <summary>The Slack channel has a Daily check already.</summary>
    DailyCheckChannelTaken,

    /// <summary>The Daily check was deleted.</summary>
    UnknownDailyCheck,

    /// <summary>Someone else changed a setting of a Daily check after the admin who changes it too had read it.</summary>
    DailyCheckChangedMeanwhile,

    /// <summary>Someone to be left out of a Daily check is not a member of its channel.</summary>
    UnknownChannelMember,

    /// <summary>What was given as a leave emoji is not the name of an emoji in Slack.</summary>
    InvalidLeaveEmoji,

    /// <summary>A Daily check has more leave emoji than one may have.</summary>
    TooManyLeaveEmoji,

    /// <summary>A new Skip date is before today.</summary>
    SkipDatePassed,

    /// <summary>There are more Skip dates than there may be.</summary>
    TooManySkipDates,

    /// <summary>The Slack app lacks a permission that Daily checks need.</summary>
    SlackPermissionMissing,

    /// <summary>The Slack workspace does not let the app do what Hasana asked.</summary>
    SlackRequestRefused,

    /// <summary>Slack has no such account, or no person uses it.</summary>
    UnknownSlackAccount,

    /// <summary>The person to tie to a Slack account has one already.</summary>
    PersonHasSlackAccount,

    /// <summary>The tie to a Slack account was removed.</summary>
    UnknownSlackTie,

    /// <summary>A reason to mention people in a Daily check is none Hasana knows.</summary>
    UnknownMentionReason,

    /// <summary>The Daily routine would be on without a step.</summary>
    DailyRoutineWithoutStep,

    /// <summary>The Daily routine would be on for chosen teams with no team chosen that takes work.</summary>
    DailyRoutineWithoutTeam,

    /// <summary>A step chosen for the Daily routine is not one Hasana has.</summary>
    UnknownDailyRoutineStep,

    /// <summary>The Daily routine is neither for everyone nor for chosen teams.</summary>
    UnknownDailyRoutineAudience,

    /// <summary>Today's update would be saved without a text.</summary>
    EmptyTodaysUpdate,

    /// <summary>The text of Today's update is too long.</summary>
    TodaysUpdateTooLong,

    /// <summary>Today's update was written for another day, or the person has nothing to write today.</summary>
    TodaysUpdateClosed,

    /// <summary>The person saved another text for today since they last saw what was saved.</summary>
    TodaysUpdateSavedMeanwhile,

    /// <summary>The reminder of the Daily routine, or its deadline without a reminder, would not come after the Reminder hour.</summary>
    DailyRoutineTimesTooEarly,

    /// <summary>The reminder of the Daily routine is not one Hasana has.</summary>
    UnknownDailyRoutineReminder,

    /// <summary>Only the asking side of a task, and the lead and Dispatchers of its team or a team above it, change its Expected deliverables.</summary>
    ExpectedDeliverableChangeNotAllowed,

    /// <summary>A closed task is reopened before its Expected deliverables change.</summary>
    ClosedTaskExpectedNotChanged,

    /// <summary>The Expected deliverable was removed.</summary>
    UnknownExpectedDeliverable,

    /// <summary>An Expected deliverable without a kind has a name.</summary>
    MissingExpectedDeliverableName,

    /// <summary>The note of an Expected deliverable is longer than the limit.</summary>
    ExpectedDeliverableNoteTooLong,

    /// <summary>The task lists as many Expected deliverables as it can.</summary>
    ExpectedDeliverableLimitReached,

    /// <summary>Someone else changed the Expected deliverable after the person who changes it too had read it.</summary>
    ExpectedDeliverableChangedMeanwhile,

    /// <summary>The assignee of a task does not review an Expected deliverable of it, nor decline to; somebody else is asked in their place.</summary>
    AssigneeNotApprover,

    /// <summary>While the assignee stalls the review of an Expected deliverable, no change of it needs fewer approvals than it did.</summary>
    FewerApprovalsAsked,

    /// <summary>An Expected deliverable that is handed over is taken back before anything else is done with it.</summary>
    ExpectedDeliverableHandedOver,

    /// <summary>An Expected deliverable marked Not needed is put back before it is handed over.</summary>
    ExpectedDeliverableNotNeeded,

    /// <summary>An Expected deliverable that somebody approves, or a Pull request, is not handed over without a review.</summary>
    ExpectedDeliverableNeedsReview,

    /// <summary>Only the asking side of a task, the lead and Dispatchers of its team or a team above it, and whoever marked an Expected deliverable Not needed, put it back.</summary>
    ExpectedDeliverablePutBackNotAllowed,

    /// <summary>An Expected deliverable is marked Not needed with a reason.</summary>
    MissingNotNeededReason,

    /// <summary>The reason an Expected deliverable is Not needed is longer than the limit.</summary>
    NotNeededReasonTooLong,

    /// <summary>An Expected deliverable in review is not changed, asked about or marked until its review is answered or taken back.</summary>
    ExpectedDeliverableInReview,

    /// <summary>An Expected deliverable that is missing or sent back is not taken back by an agent.</summary>
    ExpectedDeliverableNotHandedOver,
}
