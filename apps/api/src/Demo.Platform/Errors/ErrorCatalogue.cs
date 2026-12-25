namespace Demo.Platform.Errors;

/// <summary>
/// Every error code the API can report (D5.8). Problem details carry one in <c>code</c>; clients branch on it, never on
/// the title or detail. The OpenAPI documents export the list as the <c>ErrorCode</c> schema, so the frontend's types
/// come from here. A code is never renamed or reused once shipped.
/// </summary>
public static class ErrorCatalogue
{
    /// <summary>The request body is not JSON the endpoint accepts.</summary>
    public static ErrorDefinition MalformedJson { get; } =
        new("request.malformed_json", "The request body is not valid JSON for this endpoint.", 400);

    /// <summary>One or more fields failed validation; <c>errors</c> lists them.</summary>
    public static ErrorDefinition ValidationFailed { get; } = new("request.invalid", "One or more fields are invalid", 400);

    /// <summary>The request needs a signed-in session, and has none.</summary>
    public static ErrorDefinition Unauthenticated { get; } = new("request.unauthenticated", "Sign in required", 401);

    /// <summary>The request is refused, for a reason no more specific code names.</summary>
    public static ErrorDefinition Forbidden { get; } = new("request.forbidden", "Forbidden", 403);

    /// <summary>Nothing is at this address, or it isn't visible to the caller.</summary>
    public static ErrorDefinition NotFound { get; } = new("request.not_found", "Not found", 404);

    /// <summary>Something changed while the request was saving; trying again usually works.</summary>
    public static ErrorDefinition Conflict { get; } = new("request.conflict", "Change failed", 409);

    /// <summary>Too many requests from this caller; <c>Retry-After</c> says when to try again.</summary>
    public static ErrorDefinition RateLimited { get; } = new("request.rate_limited", "Too many requests", 429);

    /// <summary>An update or delete without <c>If-Match</c>, or with <c>If-Match: *</c> (D5.2).</summary>
    public static ErrorDefinition PreconditionRequired { get; } = new("request.precondition_required", "Send the version you changed", 428);

    /// <summary>The record changed since the client read it: its <c>If-Match</c> no longer matches (D5.2).</summary>
    public static ErrorDefinition PreconditionFailed { get; } = new("request.precondition_failed", "Changed by someone else", 412);

    /// <summary>The request needs an <c>Idempotency-Key</c> header holding a UUID, and has none (D15.1).</summary>
    public static ErrorDefinition IdempotencyKeyRequired { get; } = new("idempotency.key_required", "Send an idempotency key", 400);

    /// <summary>The key was already used for a different request (D15.1).</summary>
    public static ErrorDefinition IdempotencyKeyReused { get; } = new("idempotency.key_reused", "Key already used for another request", 409);

    /// <summary>The same request is still being worked on; <c>Retry-After</c> says when to ask again.</summary>
    public static ErrorDefinition IdempotencyInProgress { get; } = new("idempotency.in_progress", "Still working on this request", 409);

    /// <summary>
    /// The request was refused for a reason with no code of its own: a value that couldn't be bound, an unsupported method
    /// or media type. Sent with the status that fits, not always 400.
    /// </summary>
    public static ErrorDefinition Rejected { get; } = new("request.rejected", "Request not accepted", 400);

    /// <summary>The server failed; the trace id finds the logs. Sent with 500 or another 5xx.</summary>
    public static ErrorDefinition ServerError { get; } = new("server.error", "Something went wrong", 500);

    /// <summary>The caller's role lacks the permission the endpoint needs; the problem names it (D8.3 (2)).</summary>
    public static ErrorDefinition PermissionDenied { get; } = new("permission.denied", "Permission denied", 403);

    /// <summary>The change is tenant-wide, and the caller works in only some stores (D6.4).</summary>
    public static ErrorDefinition AllStoresRequired { get; } = new("permission.all_stores_required", "All stores required", 403);

    /// <summary>The email or password is wrong, or the account has no access to this restaurant.</summary>
    public static ErrorDefinition SignInFailed { get; } = new("auth.sign_in_failed", "Sign-in failed", 401);

    /// <summary>The second-factor code is wrong or expired, or the pending sign-in timed out.</summary>
    public static ErrorDefinition SecondFactorFailed { get; } = new("auth.second_factor_failed", "Sign-in failed", 401);

    /// <summary>The restaurant (or, for platform staff, the platform) requires MFA, and it must be set up before anything else.</summary>
    public static ErrorDefinition MfaSetupRequired { get; } = new("auth.mfa_setup_required", "Set up MFA first", 403);

    /// <summary>The action needs MFA in the last 5 minutes: step up first (D7.3 (3)).</summary>
    public static ErrorDefinition StepUpRequired { get; } = new("auth.step_up_required", "Confirm it's you", 403);

    /// <summary>The performance page compares one report at a time in the whole app (D13.1).</summary>
    public static ErrorDefinition ComparisonRunning { get; } = new("performance.running", "Another run is in progress", 409);

    /// <summary>Every place for a visitor's own restaurant is taken (D10.2).</summary>
    public static ErrorDefinition DemoRestaurantsFull { get; } = new("demo.restaurants_full", "All demo places are in use", 409);

    /// <summary>The visitor has already made a restaurant of their own.</summary>
    public static ErrorDefinition DemoRestaurantUsed { get; } = new("demo.restaurant_used", "You've had your restaurant", 409);

    /// <summary>Demo personas are shared, so they can't act on other visitors' sessions.</summary>
    public static ErrorDefinition DemoPersona { get; } = new("auth.demo_persona", "Not available for demo accounts", 403);

    /// <summary>Demo accounts are shared, so their MFA can't be changed.</summary>
    public static ErrorDefinition MfaDemoPersona { get; } = new("mfa.demo_persona", "Not available for demo accounts", 403);

    /// <summary>An authenticator app is already on.</summary>
    public static ErrorDefinition MfaAuthenticatorOn { get; } = new("mfa.authenticator_on", "Authenticator already on", 409);

    /// <summary>The authenticator or recovery code wasn't accepted.</summary>
    public static ErrorDefinition MfaCodeInvalid { get; } = new("mfa.code_invalid", "Code not accepted", 400);

    /// <summary>The change needs MFA on, and it is off.</summary>
    public static ErrorDefinition MfaOff { get; } = new("mfa.off", "MFA is off", 409);

    /// <summary>The restaurant requires MFA, so the last method can't be removed.</summary>
    public static ErrorDefinition MfaRequiredByTenant { get; } = new("mfa.required_by_tenant", "MFA required", 409);

    /// <summary>The account has as many passkeys as it may.</summary>
    public static ErrorDefinition MfaPasskeyLimit { get; } = new("mfa.passkey_limit", "Passkey limit reached", 409);

    /// <summary>The passkey the browser returned couldn't be verified.</summary>
    public static ErrorDefinition MfaPasskeyInvalid { get; } = new("mfa.passkey_invalid", "Passkey not added", 400);

    /// <summary>A state-changing request came from another site (D5.7).</summary>
    public static ErrorDefinition CsrfOriginRefused { get; } = new("csrf.origin_refused", "Request refused", 403);

    /// <summary>The CSRF token is missing or doesn't match the session (D5.7); fetch a fresh one and retry.</summary>
    public static ErrorDefinition CsrfTokenInvalid { get; } = new("csrf.token_invalid", "Request refused", 403);

    /// <summary>The invite link is wrong, used, revoked or expired; every case gets this answer.</summary>
    public static ErrorDefinition InviteInvalid { get; } = new("invite.invalid", "Invite not valid", 400);

    /// <summary>The invite is for another email than the signed-in account's (D7.4 (2)).</summary>
    public static ErrorDefinition InviteWrongAccount { get; } = new("invite.wrong_account", "Invite is for another account", 403);

    /// <summary>The email already belongs to a member of this restaurant.</summary>
    public static ErrorDefinition InviteAlreadyMember { get; } = new("invite.already_member", "Already a member", 409);

    /// <summary>The email already has an open invite to this restaurant.</summary>
    public static ErrorDefinition InvitePending { get; } = new("invite.pending", "Invite already sent", 409);

    /// <summary>The grant ceiling refused the role or stores the invite would give (D1.3d, D6.4); <c>missing</c> lists the keys.</summary>
    public static ErrorDefinition GrantRefused { get; } = new("permission.grant_refused", "Can't give that access", 403);

    /// <summary>The demo doesn't allow it: a demo account asked, or it would change a restaurant all visitors share (D21.1 (7)).</summary>
    public static ErrorDefinition DemoActionBlocked { get; } = new("demo.action_blocked", "Not available in the demo", 403);

    /// <summary>The tenant's data is in a database of its own, which the admin app doesn't reach.</summary>
    public static ErrorDefinition OwnDatabase { get; } = new("tenant.own_database", "Restaurant has its own database", 409);

    /// <summary>The restaurant can be looked at, and nobody changes it.</summary>
    public static ErrorDefinition RestaurantReadOnly { get; } = new("tenant.read_only", "Restaurant is read-only", 409);

    /// <summary>Another tenant already has this slug; slugs stay taken after a tenant is deleted, except a visitor's restaurant's.</summary>
    public static ErrorDefinition TenantSlugTaken { get; } = new("tenant.slug_taken", "Slug taken", 409);

    /// <summary>Another store of the tenant already has this slug; an archived store keeps its slug.</summary>
    public static ErrorDefinition StoreSlugTaken { get; } = new("store.slug_taken", "Slug taken", 409);

    /// <summary>Staff can't suspend or unsuspend themselves; a colleague does it.</summary>
    public static ErrorDefinition StaffOwnAccount { get; } = new("staff.own_account", "Not on your own account", 409);

    /// <summary>The admin already has a support session open; each has one at a time.</summary>
    public static ErrorDefinition SupportSessionActive { get; } = new("support.session_active", "Support session already open", 409);

    /// <summary>A support session tried to change something; it can only look.</summary>
    public static ErrorDefinition SupportReadOnly { get; } = new("support.read_only", "Support session is read-only", 403);

    /// <summary>The support link's code is unknown, used, expired, or its session has ended.</summary>
    public static ErrorDefinition SupportHandoffInvalid { get; } = new("support.handoff_invalid", "Support link no longer works", 400);

    /// <summary>The tenant's plan has no room for one more.</summary>
    public static ErrorDefinition PlanLimitReached { get; } = new("plan.limit_reached", "Plan limit reached", 409);

    /// <summary>The menu has as many of these as it may (D21.2).</summary>
    public static ErrorDefinition MenuLimitReached { get; } = new("menu.limit_reached", "Menu limit reached", 409);

    /// <summary>The tenant's currency can't change while its menu has prices in it, or once a store has taxes.</summary>
    public static ErrorDefinition TenantCurrencyInUse { get; } = new("tenant.currency_in_use", "Currency in use", 409);

    /// <summary>Platform staff switched this feature off for the tenant, so it can't change.</summary>
    public static ErrorDefinition FeatureOff { get; } = new("feature.off", "Feature switched off", 409);

    /// <summary>The change would leave the restaurant without an Owner who has joined (D1.3d).</summary>
    public static ErrorDefinition MemberLastOwner { get; } = new("member.last_owner", "Last Owner", 409);

    /// <summary>The ownership change doesn't fit the members as they are now, such as moving it to someone who hasn't joined.</summary>
    public static ErrorDefinition MemberOwnershipRefused { get; } = new("member.ownership_refused", "Can't change ownership", 409);

    /// <summary>The reset link is wrong, used or expired, or was requested on another restaurant's site.</summary>
    public static ErrorDefinition PasswordResetInvalid { get; } = new("password.reset_invalid", "Reset link not valid", 400);

    /// <summary>The order costs something else than the customer saw; <c>quote</c> has the new price. Nothing was charged.</summary>
    public static ErrorDefinition CheckoutTotalChanged { get; } = new("checkout.total_changed", "Total changed", 409);

    /// <summary>The store can't take the order now; <c>quote</c> says why.</summary>
    public static ErrorDefinition CheckoutNotOrderable { get; } = new("checkout.not_orderable", "Order can't be placed", 409);

    /// <summary>The pickup time is full, past or not one the store offers.</summary>
    public static ErrorDefinition CheckoutPickupTimeGone { get; } = new("checkout.pickup_time_gone", "Pickup time not available", 409);

    /// <summary>The code on the table was changed or replaced, or belongs to another store.</summary>
    public static ErrorDefinition CheckoutTableCodeInvalid { get; } = new("checkout.table_code_invalid", "Table code not valid", 409);

    /// <summary>The order this one would replace is paid or being paid.</summary>
    public static ErrorDefinition CheckoutAlreadyPaid { get; } = new("checkout.already_paid", "Already paid", 409);

    /// <summary>The total is under the least a card payment can be.</summary>
    public static ErrorDefinition CheckoutTotalTooSmall { get; } = new("checkout.total_too_small", "Total too small", 409);

    /// <summary>A visitor's own demo restaurant has had all the orders it takes in a day.</summary>
    public static ErrorDefinition CheckoutOrderLimitReached { get; } = new("checkout.order_limit_reached", "No more orders today", 409);

    /// <summary>The payment provider couldn't be used. Nothing was charged.</summary>
    public static ErrorDefinition CheckoutPaymentUnavailable { get; } = new("checkout.payment_unavailable", "Payments not available", 503);

    /// <summary>Someone moved the order first; <c>order</c> says where it is and who did it.</summary>
    public static ErrorDefinition OrderMoved { get; } = new("order.moved", "Order already moved", 409);

    /// <summary>The order can't get that status from the one it has; <c>order</c> says which that is.</summary>
    public static ErrorDefinition OrderStepRefused { get; } = new("order.step_refused", "Order can't get that status", 409);

    /// <summary>The order's payment is through or on its way, so it can't be cancelled as unpaid.</summary>
    public static ErrorDefinition OrderPaymentStarted { get; } = new("order.payment_started", "Order is being paid", 409);

    /// <summary>There is nothing to give back for the order: nobody paid for it, all of it went back, or another provider has the money.</summary>
    public static ErrorDefinition OrderNotRefundable { get; } = new("order.not_refundable", "Order can't be refunded", 409);

    /// <summary>One of the customer's orders isn't finished, so their details are still needed.</summary>
    public static ErrorDefinition CustomerOrderUnderWay { get; } = new("customer.order_under_way", "Customer has an order under way", 409);

    /// <summary>Every code, in catalogue order.</summary>
    public static IReadOnlyList<ErrorDefinition> All { get; } =
    [
        MalformedJson, ValidationFailed, Unauthenticated, Forbidden, NotFound, Conflict, RateLimited, Rejected, ServerError,
        PreconditionRequired, PreconditionFailed,
        IdempotencyKeyRequired, IdempotencyKeyReused, IdempotencyInProgress,
        PermissionDenied, AllStoresRequired,
        ComparisonRunning,
        SignInFailed, SecondFactorFailed, MfaSetupRequired, StepUpRequired,
        DemoPersona, MfaDemoPersona, MfaAuthenticatorOn, MfaCodeInvalid, MfaOff, MfaRequiredByTenant, MfaPasskeyLimit, MfaPasskeyInvalid,
        CsrfOriginRefused, CsrfTokenInvalid,
        InviteInvalid, InviteWrongAccount, InviteAlreadyMember, InvitePending, GrantRefused,
        PasswordResetInvalid,
        DemoActionBlocked, DemoRestaurantsFull, DemoRestaurantUsed, OwnDatabase, RestaurantReadOnly, TenantSlugTaken, StoreSlugTaken, StaffOwnAccount, SupportSessionActive, SupportReadOnly, SupportHandoffInvalid, PlanLimitReached, FeatureOff,
        MemberLastOwner, MemberOwnershipRefused,
        MenuLimitReached, TenantCurrencyInUse,
        CheckoutTotalChanged, CheckoutNotOrderable, CheckoutPickupTimeGone, CheckoutTableCodeInvalid, CheckoutAlreadyPaid,
        CheckoutTotalTooSmall, CheckoutPaymentUnavailable, CheckoutOrderLimitReached,
        OrderMoved, OrderStepRefused, OrderPaymentStarted, OrderNotRefundable,
        CustomerOrderUnderWay,
    ];

    private static readonly Dictionary<string, ErrorDefinition> _byCode = All.ToDictionary(error => error.Code);

    /// <summary>The definition with this code; <see langword="null"/> for a code that isn't catalogued.</summary>
    public static ErrorDefinition? Find(string code) => _byCode.GetValueOrDefault(code);

    /// <summary>
    /// The general code for a status, for problems no specific code describes (framework 401s, 404s, 500s); the problem
    /// keeps its own status. Validation problems get <see cref="ValidationFailed"/> instead, since only they list fields.
    /// </summary>
    public static ErrorDefinition ForStatus(int status) => status switch
    {
        401 => Unauthenticated,
        403 => Forbidden,
        404 => NotFound,
        409 => Conflict,
        412 => PreconditionFailed,
        428 => PreconditionRequired,
        429 => RateLimited,
        >= 500 => ServerError,
        _ => Rejected,
    };
}
