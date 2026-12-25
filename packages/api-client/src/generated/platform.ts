// Generated from apps/api/openapi by openapi-typescript. Run `pnpm api-client:generate`; don't edit.

export interface paths {
    "/api/auth/sign-in": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Sign in to this restaurant
         * @description Needs the account's password and a membership in the host's tenant. Every failure gets the same answer, and 5 failures in a row lock the account for 15 minutes. An account with MFA gets 202 and the methods it can use: send a code to /sign-in/second-factor within 5 minutes, or sign in with a passkey instead.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["SignInRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["SignInResponse"];
                    };
                };
                /** @description Accepted */
                202: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["SecondFactorRequiredResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/sign-in/second-factor": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Finish signing in with an authenticator code or a recovery code
         * @description Needs the password step on this host in the last 5 minutes. Each code works once; wrong codes count toward the lockout. Every failure gets the same answer.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["SecondFactorRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["SignInResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/passkey/options": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Start signing in with a passkey
         * @description WebAuthn request options for navigator.credentials.get, for any passkey on the bare domain. Send the result to /passkey/sign-in within 5 minutes. Replaces a password step waiting for its second factor in this browser.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["JsonElement"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/passkey/sign-in": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Sign in to this restaurant with a passkey
         * @description A passkey is a complete sign-in on its own: no password and no second factor. Needs a membership in the host's tenant. Every failure gets the same answer.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["PasskeySignInRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["SignInResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/sign-out": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /** Sign out this browser */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/csrf-token": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Get a token for writes
         * @description Sets the __Host-XSRF-TOKEN cookie. Every write sends its value in the X-XSRF-TOKEN header; the token belongs to the signed-in user, so sign-in and sign-out clear it.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/sessions": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** List your sessions in this restaurant */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["SessionListResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/sessions/{sessionId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        post?: never;
        /** Sign out one of your sessions */
        delete: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    sessionId: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
            };
        };
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/sessions/sign-out-others": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Sign out everywhere else
         * @description Ends your other sessions here at once, and your sessions in other restaurants within 5 minutes.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/mfa": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Your MFA methods
         * @description Whether an authenticator app is on, how many recovery codes are left, your passkeys, and whether this restaurant requires MFA for all staff.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["MfaStatusResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/mfa/authenticator/setup": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Start setting up an authenticator app
         * @description Returns a new secret to add to the app, as text and as an otpauth:// link for a QR code. It stays inactive until a code from it is confirmed; setting up again replaces it.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["AuthenticatorSetupResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/mfa/authenticator/confirm": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Turn the authenticator app on with a code from it
         * @description Makes the secret from setup active. When the account has no recovery codes, returns 10 new ones: they are shown only this once. Your other sessions end within 5 minutes.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["ConfirmAuthenticatorRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["RecoveryCodesResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/mfa/authenticator": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        post?: never;
        /**
         * Turn the authenticator app off
         * @description Without a passkey left, MFA goes off and the recovery codes stop working. Refused when it is your last method and this restaurant requires MFA. Your other sessions end within 5 minutes.
         */
        delete: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/mfa/recovery-codes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Get 10 new recovery codes
         * @description The old codes stop working. The new ones are shown only this once.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["RecoveryCodesResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/mfa/passkeys/options": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Start adding a passkey
         * @description WebAuthn creation options for navigator.credentials.create. The passkey belongs to the bare domain, so it works in every restaurant you are a member of. Send the result to POST /api/auth/mfa/passkeys within 5 minutes.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["JsonElement"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/mfa/passkeys": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Add a passkey
         * @description Checks the credential against the options from this browser. When the account has no recovery codes, returns 10 new ones: they are shown only this once. Up to 10 passkeys. Your other sessions end within 5 minutes.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["AddPasskeyRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["PasskeyAddedResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/mfa/passkeys/{id}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        post?: never;
        /**
         * Remove a passkey
         * @description The id is the credential id, base64url-encoded, as GET /api/auth/mfa lists it. Refused when it is your last method and this restaurant requires MFA. Your other sessions end within 5 minutes.
         */
        delete: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/invites/lookup": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Read an invite before accepting it
         * @description The token from the invite link. Every invite that can't be accepted (wrong, used, revoked, expired, or for another restaurant) gets the same answer.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["InviteTokenRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["InviteLookupResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/invites/accept": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Accept an invite
         * @description Joins with a new account for the invited email, or with the existing account's password. Accepting proves the email. Then sign in as usual, with MFA when the account or restaurant needs it. A browser signed in as another account is refused.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["AcceptInviteRequest"];
                };
            };
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/password-reset": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Email a password-reset link
         * @description Always 202, whether or not the email has an account in this restaurant; when it has, a link valid for 30 minutes is emailed, at most once in 5 minutes. Demo personas can't be reset.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["PasswordResetRequest"];
                };
            };
            responses: {
                /** @description Accepted */
                202: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/password-reset/confirm": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Set a new password with a reset link
         * @description Works once, within 30 minutes, on the host the link came from. Ends the account's sessions in this restaurant at once and in others within 5 minutes; sign in again afterwards, with MFA if the account has it.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["ConfirmPasswordResetRequest"];
                };
            };
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/demo/{persona}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Sign in as one of this restaurant's demo personas
         * @description persona is a fixed key: owner, manager, reports, auditor or analyst. Signs in this tenant's shared demo account with that key for 2 hours, without a password or MFA; a new session each time. 404 for any other key, a key this tenant has no persona for, or when demo sign-in is off.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    persona: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["SignInResponse"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/support": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Enter this restaurant's back office through a support session
         * @description Exchanges the one-time code from the admin app's link for a support sign-in in this browser, until the session ends. The code works once, within 60 seconds of the link, and only on its tenant's host.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["SupportSignInRequest"];
                };
            };
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/auth/visit": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Open a visitor's own restaurant in this browser
         * @description Swaps the code from the admin app's link, sent in X-Visit-Code, for a cookie. 404 for a code that is wrong, over a minute old or for another restaurant, as at an address nobody has.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/auth/csrf-token": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Get a token for writes
         * @description Sets the __Host-XSRF-TOKEN cookie on the admin host. Every write sends its value in the X-XSRF-TOKEN header; sign-in, step-up and sign-out clear it.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/auth/sign-in": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Sign in as platform staff
         * @description Every failure gets the same answer, and 5 failures in a row lock the account for 15 minutes. An account with MFA gets 202 and its methods: send a code to /sign-in/second-factor within 5 minutes. An account without MFA gets a session that can only set it up (mfaSetupRequired).
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["SignInRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["PlatformSignInResponse"];
                    };
                };
                /** @description Accepted */
                202: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["SecondFactorRequiredResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/auth/sign-in/second-factor": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Finish signing in with an authenticator code or a recovery code
         * @description Needs the password step in this browser in the last 5 minutes. Each code works once; wrong codes count toward the lockout.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["SecondFactorRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["PlatformSignInResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/auth/sign-out": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Sign out
         * @description Ends this session and any support session at once, and the account's other platform sessions within 5 minutes.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/auth/session": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The signed-in platform session */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["PlatformSessionResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/auth/step-up": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Confirm it's you with a second factor
         * @description Risky actions need MFA in the last 5 minutes (403 auth.step_up_required). A wrong code counts toward the lockout.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["SecondFactorRequest"];
                };
            };
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/auth/mfa/authenticator/setup": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Start setting up an authenticator app
         * @description Returns a new secret, as text and as an otpauth:// link for a QR code. It stays inactive until a code from it is confirmed.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["AuthenticatorSetupResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/auth/mfa/authenticator/confirm": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Turn the authenticator app on with a code from it
         * @description Turns MFA on, returns 10 recovery codes (shown only this once) and makes this a full session.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["ConfirmAuthenticatorRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["RecoveryCodesResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * List every tenant
         * @description Each tenant that isn't deleted, by name, with its status, market and how many stores it has.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["TenantListResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        /**
         * Create a tenant
         * @description Adds the tenant, its host {slug}.<domain> and its placement in the main database. The slug can't change later. Not for demo admins.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["CreateTenantRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        /** @description The version to send in If-Match when changing the resource. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["TenantResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{id}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * One tenant
         * @description The tenant with its hosts. The ETag header (and etag) is the version to send in If-Match when changing it.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        /** @description The version to send in If-Match when changing the resource. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["TenantResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        /**
         * Change a tenant's name, market, currency or time zone
         * @description Needs If-Match with the tenant's ETag. The demo's shared tenants keep their market and currency.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["UpdateTenantRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        /** @description The version to send in If-Match when changing the resource. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["TenantResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Precondition Failed */
                412: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Precondition Required */
                428: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        post?: never;
        /**
         * Delete a tenant
         * @description A soft delete: the tenant leaves every list, its hosts stop being served, its sessions end and its slug stays taken. A visitor's own restaurant is cleared away for good within a minute, which frees its slug. Needs If-Match and MFA in the last 5 minutes.
         */
        delete: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Precondition Failed */
                412: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Precondition Required */
                428: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{id}/suspend": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Suspend a tenant
         * @description Its hosts stop being served and every session in it ends. Needs MFA in the last 5 minutes. Suspending a suspended tenant changes nothing.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        /** @description The version to send in If-Match when changing the resource. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["TenantResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{id}/reactivate": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Reactivate a suspended tenant
         * @description Its hosts are served again; ended sessions stay ended. Reactivating an active tenant changes nothing.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        /** @description The version to send in If-Match when changing the resource. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["TenantResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{tenantId}/stores": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * A tenant's stores
         * @description Every store that isn't archived, by name, inactive ones included. Each etag is the version to send in If-Match when changing that store.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    tenantId: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["StoreListResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        /**
         * Add a store
         * @description The slug is the store's path on the tenant's host and can't change later. Refused when the plan has no room for another active store. Not for shared demo restaurants.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    tenantId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["AddStoreRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        /** @description The version to send in If-Match when changing the resource. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["StoreResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{tenantId}/stores/{storeId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Change a store's time zone or tax market
         * @description Needs If-Match with the store's ETag. Sales count under the new time zone from the next trading day. Not for shared demo restaurants.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    tenantId: string;
                    storeId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["UpdateStoreRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        /** @description The version to send in If-Match when changing the resource. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["StoreResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Precondition Failed */
                412: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Precondition Required */
                428: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{tenantId}/stores/{storeId}/deactivate": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Deactivate a store
         * @description The store stops taking orders and keeps its data and slug. Deactivating an inactive store changes nothing.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    tenantId: string;
                    storeId: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        /** @description The version to send in If-Match when changing the resource. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["StoreResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{tenantId}/stores/{storeId}/reactivate": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Reactivate a store
         * @description The store can take orders again. Refused when the plan has no room for another active store. Reactivating an active store changes nothing.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    tenantId: string;
                    storeId: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        /** @description The version to send in If-Match when changing the resource. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["StoreResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{tenantId}/devices": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * A tenant's devices
         * @description Every POS terminal and kiosk, by store and name.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    tenantId: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["PlatformDeviceListResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{tenantId}/devices/{deviceId}/disable": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Disable a tenant's device
         * @description The device stops working and no longer counts against the plan; the restaurant can pair it again. Disabling a disabled device changes nothing. Not for shared demo restaurants.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    tenantId: string;
                    deviceId: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        /** @description The version to send in If-Match when changing the resource. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["DeviceResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{tenantId}/payments": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * A tenant's payment settings
         * @description The platform payment account for the tenant's market, with the names its keys are kept under (never the keys), and each store's payment settings.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    tenantId: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["PlatformPaymentSettingsResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/plans": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The plans
         * @description Every plan and its limits, smallest first.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["PlanListResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/health": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * How the platform is doing
         * @description Each job's newest run and the recent ones that failed or were cut short, the outbox, email, migrations, rate limits and backups. Demo admins don't get error texts.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["PlatformHealthResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/auth/demo": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Sign in as a temporary demo platform admin
         * @description Makes a new staff identity for this visitor ("Demo admin #1234"), deleted after 24 hours, and signs it in for 2 hours with MFA and step-up counted as done. 404 when demo sign-in is off.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["PlatformSignInResponse"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{tenantId}/plan": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * A tenant's plan, use and features
         * @description How much of each limit the tenant uses, and which features are on. The ETag is the tenant's version.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    tenantId: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        /** @description The version to send in If-Match when changing the resource. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["TenantPlanResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        /**
         * Change a tenant's plan and features
         * @description Needs If-Match with the tenant's ETag. A plan smaller than the tenant's use removes nothing; it refuses additions until there is room. Not for shared demo restaurants.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    tenantId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["UpdateTenantPlanRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        /** @description The version to send in If-Match when changing the resource. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["TenantPlanResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Precondition Failed */
                412: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Precondition Required */
                428: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/users": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Find an account by email
         * @description An exact match on the whole address, with the account's memberships in every tenant. Nothing is listed without an email.
         */
        get: {
            parameters: {
                query?: {
                    email?: string;
                };
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["UserAccountResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/users/{id}/lock": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Lock an account
         * @description The person can't sign in to any tenant until unlocked, and every session they have ends. Not for demo accounts.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["UserAccountResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/users/{id}/unlock": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Unlock an account
         * @description Ends a lock by staff or by failed sign-ins. Not for demo accounts.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["UserAccountResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/users/{id}/reset-mfa": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Reset an account's MFA
         * @description Removes the authenticator app, passkeys and recovery codes, and ends every session. Needs MFA in the last 5 minutes. Not for demo accounts.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["UserAccountResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/users/{id}/sign-out": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Sign an account out everywhere
         * @description Ends every session the person has, in every tenant. Needs MFA in the last 5 minutes. Not for demo accounts.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["UserAccountResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{tenantId}/members": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * A tenant's members
         * @description Everyone who has joined or has been invited, Owners first.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    tenantId: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["MemberListResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{tenantId}/owners": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Invite an Owner
         * @description Adds the person as an Owner who hasn't joined yet and emails them a link to the tenant's own site, valid for 7 days. To replace an Owner, invite the new one, then remove the old one. A shared demo restaurant can't invite.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    tenantId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["OwnerInviteRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["MemberResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{tenantId}/ownership": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Transfer ownership
         * @description Makes a member who has joined an Owner and moves the chosen Owner to Manager, together. Needs MFA in the last 5 minutes.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    tenantId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["OwnershipTransferRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["MemberListResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/tenants/{tenantId}/owners/{membershipId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        post?: never;
        /**
         * Remove an Owner
         * @description Withdraws an Owner's invite, or removes an Owner who has joined and ends their sessions in this tenant. The last Owner who has joined can't be removed.
         */
        delete: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    tenantId: string;
                    membershipId: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/staff": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Platform staff
         * @description Every staff account by name, without the demo's temporary admins. A demo admin gets only their own account.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["StaffListResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/staff/{id}/sign-out": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * End a staff member's sessions
         * @description Every admin session they have ends within 5 minutes, and any support session at once. They can sign in again. Needs MFA in the last 5 minutes.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["StaffMemberResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/staff/{id}/suspend": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Suspend a staff member
         * @description They can't sign in until unsuspended, their admin sessions end within 5 minutes and any support session ends at once. Needs MFA in the last 5 minutes. Nobody can suspend themselves. Suspending a suspended account changes nothing.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["StaffMemberResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/staff/{id}/unsuspend": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Let a suspended staff member sign in again
         * @description Needs MFA in the last 5 minutes. On an account that isn't suspended it changes nothing.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["StaffMemberResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/audit": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The audit log across the platform
         * @description Newest first, 50 a page by default, with the filters of the restaurant's view and a tenant: a restaurant's id, or "platform" for platform-only events. IP address and user agent are shown to platform admins only, not demo admins.
         */
        get: {
            parameters: {
                query?: {
                    /** @description Only entries by this actor: a membership for staff, a platform user for platform staff. */
                    actorId?: string;
                    /** @description Only entries by this kind of actor, such as staffMember or platformStaff. */
                    actorType?: string;
                    /** @description An action, such as store.updated, or a prefix ending in a dot (support. for every support event). */
                    action?: string;
                    /** @description Only entries about this kind of row, such as Store. */
                    entityType?: string;
                    /** @description Only entries about this row; give the entity type with it. */
                    entityKey?: string;
                    /** @description Only entries made in this support session. */
                    supportSessionId?: string;
                    /** @description Entries at or after this time. */
                    from?: unknown;
                    /** @description Entries before this time. */
                    to?: unknown;
                    /** @description The nextCursor of the page before, for the page after it. */
                    cursor?: string;
                    /** @description Entries a page, 1 to 100; 50 when left out. */
                    limit?: number;
                    /** @description A restaurant's id, or "platform" for platform-only events; every tenant when left out. */
                    tenant?: string;
                };
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["AuditLogPageResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/audit/verify": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Verify every audit chain now
         * @description Runs the nightly check of the main database at once and returns each broken chain with the first entry that fails. Restaurants with a database of their own are checked by its worker. Not for demo admins.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["AuditVerifyResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/support-sessions": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Open support sessions
         * @description Every admin's open sessions, oldest first. A demo admin gets only their own.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["SupportSessionListResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        /**
         * Start a support session in a tenant
         * @description Needs a reason, which the tenant sees in its audit log, and MFA in the last 5 minutes. It lasts at most 60 minutes, or 15 without use, and an admin has one at a time. Demo admins can start one only in the demo's shared restaurants.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["StartSupportSessionRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["SupportSessionResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/support-sessions/{id}/end": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * End a support session
         * @description Your own or a colleague's; it stops working at once. Ending a session that has ended changes nothing.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/support-sessions/{id}/allow-changes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Allow your support session to make changes
         * @description Needs a reason, which the tenant sees in its audit log, and MFA in the last 5 minutes. For the rest of the session it may make the changes the Platform Support set covers; the rest stays refused. Asking again changes nothing. 404 unless the session is yours and open.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["AllowSupportChangesRequest"];
                };
            };
            responses: {
                /** @description No Content */
                204: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content?: never;
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/support-sessions/{id}/handoff": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Open your support session in the tenant's back office
         * @description A link to the tenant's back office with a code that signs this browser in to your open session there. The code works once, for 60 seconds; asking again replaces it. 404 unless the session is yours and open.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    id: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["SupportHandoffResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/visitor-restaurant": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Your own demo restaurant
         * @description The restaurant this demo admin made, if any, and how many of the demo's places are free. 404 for anyone but a demo admin.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["VisitorRestaurantStatusResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        put?: never;
        /**
         * Make a demo restaurant of your own
         * @description Takes a free place, demo-01 to demo-20, and sets up a store that is open day and night, with a menu and taxes. One at a time for each visitor. It lasts up to 24 hours, or until nobody has had it open for two. When an earlier try stopped halfway, sending this again finishes that restaurant and leaves its name and market as they are.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["CreateVisitorRestaurantRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["VisitorRestaurantResponse"];
                    };
                };
                /** @description Bad Request */
                400: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["HttpValidationProblemDetails"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Too Many Requests */
                429: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/platform/visitor-restaurant/link": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Get a link into your restaurant
         * @description Opens the restaurant in the browser that follows it within a minute, until the restaurant ends. Every other browser finds nothing at its address.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["VisitorRestaurantLinkResponse"];
                    };
                };
                /** @description Unauthorized */
                401: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Forbidden */
                403: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Conflict */
                409: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
            };
        };
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
}
export type webhooks = Record<string, never>;
export interface components {
    schemas: {
        AcceptInviteRequest: {
            token: string;
            password: string;
        };
        /**
         * @description Who acted, as the audit log records it (D1.2l, D8.2 (3)).
         * @enum {unknown}
         */
        ActorType: "staffMember" | "platformStaff" | "customer" | "device" | "system" | "anonymous";
        /** @description A new passkey, as navigator.credentials.create returned it. */
        AddPasskeyRequest: {
            /** @description The PublicKeyCredential, serialised with toJSON(). */
            credential: components["schemas"]["JsonElement"];
            /** @description A name to tell it apart, such as "Work laptop"; "Passkey" when left out. */
            name?: null | string;
        };
        /** @description A new store. */
        AddStoreRequest: {
            /** @description The path, such as `austin`: 3–63 lower-case letters, digits and hyphens, not reserved. It can't change later. */
            slug: string;
            /** @description The store's name. */
            name: string;
            /** @description An IANA time zone, such as `America/New_York`. */
            timeZone: string;
            /** @description The tax market: US, or AU for Australia and New Zealand. */
            taxMarket: components["schemas"]["Market"];
        };
        /** @description Why a support session needs to make changes. */
        AllowSupportChangesRequest: {
            /** @description The same rule as for starting a session. The tenant sees it. */
            reason: string;
        };
        /** @description A broken audit chain. */
        AuditChainBreakResponse: {
            /**
             * Format: uuid
             * @description The restaurant whose chain broke; `null` for the platform's chain.
             */
            tenantId: null | string;
            /**
             * Format: int64
             * @description The first entry that fails the check.
             */
            seq: number;
            /** @description What is wrong with it. */
            problem: string;
        };
        /** @description One audit entry. Personal data was recorded as changed, without its values. */
        AuditEntryResponse: {
            /**
             * Format: uuid
             * @description The entry.
             */
            id: string;
            /**
             * Format: uuid
             * @description The restaurant it belongs to; `null` for a platform-only event.
             */
            tenantId: null | string;
            /** @description The restaurant's name, in the platform view. */
            tenantName: null | string;
            /**
             * Format: date-time
             * @description When it happened.
             */
            at: unknown;
            /** @description Who acted. */
            actorType: components["schemas"]["ActorType"];
            /**
             * Format: uuid
             * @description Their membership or platform account, where there is one.
             */
            actorId: null | string;
            /** @description Their name at the time. */
            actorName: string;
            /**
             * Format: uuid
             * @description The support session it was made in, if any.
             */
            supportSessionId: null | string;
            /** @description What happened, such as `store.updated`. */
            action: string;
            /** @description The kind of row. */
            entityType: null | string;
            /** @description Which row. */
            entityKey: null | string;
            changes: null | components["schemas"]["JsonElement"];
            /** @description Why, where the action needs one. */
            reason: null | string;
            /** @description Where the request came from; only in a platform admin's view. */
            ipAddress: null | string;
            /** @description The browser or app; only in a platform admin's view. */
            userAgent: null | string;
            /** @description The request's trace, to find it in the logs. */
            traceId: null | string;
        };
        /** @description One page of audit entries, newest first. */
        AuditLogPageResponse: {
            /** @description The entries. */
            entries: components["schemas"]["AuditEntryResponse"][];
            /** @description Pass as `cursor` for the next page; `null` on the last page. */
            nextCursor: null | string;
        };
        /** @description The result of checking every audit chain. */
        AuditVerifyResponse: {
            /**
             * Format: date-time
             * @description When the check ran.
             */
            checkedAt: unknown;
            /** @description Each broken chain; empty when every entry checks out. */
            breaks: components["schemas"]["AuditChainBreakResponse"][];
        };
        /** @description A new authenticator secret, inactive until a code from it is confirmed. */
        AuthenticatorSetupResponse: {
            /** @description The secret to type into the app, in lowercase groups of 4. */
            sharedKey: string;
            /** @description The same secret as an otpauth:// link, for a QR code. */
            authenticatorUri: string;
        };
        /**
         * @description Whether backups run.
         * @enum {unknown}
         */
        BackupStatus: "notSetUp";
        /** @description A code from the authenticator app being set up. */
        ConfirmAuthenticatorRequest: {
            /** @description The 6-digit code the app shows now. */
            code: string;
        };
        ConfirmPasswordResetRequest: {
            token: string;
            newPassword: string;
        };
        /** @description A new tenant. */
        CreateTenantRequest: {
            /** @description The host label, such as `harbor-grill`: 3–63 lower-case letters, digits and hyphens, not reserved. It can't change later. */
            slug: string;
            /** @description The restaurant's name. */
            name: string;
            /** @description The tax market: US, or AU for Australia and New Zealand. */
            market: components["schemas"]["Market"];
            /** @description USD for the US market; AUD or NZD for AU. */
            currency: string;
            /** @description An IANA time zone, such as `America/New_York`. */
            timeZone: string;
        };
        /** @description A visitor's new restaurant. */
        CreateVisitorRestaurantRequest: {
            /** @description Its name, up to 40 characters, without links, contact details, markup or bad language. Required. */
            name?: null | string;
            market?: null | components["schemas"]["Market"];
        };
        /** @description A POS terminal or kiosk. */
        DeviceResponse: {
            /**
             * Format: uuid
             * @description The device's id.
             */
            id: string;
            /**
             * Format: uuid
             * @description The store it belongs to.
             */
            storeId: string;
            /** @description That store's name. */
            storeName: string;
            /** @description POS or kiosk. */
            type: components["schemas"]["DeviceType"];
            /** @description What staff call it, such as Front counter. */
            name: string;
            /** @description Unpaired (waiting for a pairing code to be used), active or disabled. */
            status: components["schemas"]["DeviceStatus"];
            /**
             * Format: date-time
             * @description When its current pairing code stops working; null when it has none.
             */
            pairingCodeExpiresAt: unknown;
            /** @description The card reader linked to it, if any. */
            readerId: null | string;
            /**
             * Format: date-time
             * @description When it last called the API; null when it never has.
             */
            lastSeenAt: unknown;
            /** @description POS: whether it takes cash. */
            allowCash: boolean;
            /**
             * Format: int32
             * @description Kiosk: seconds without a touch before it starts over.
             */
            idleResetSeconds: number;
            /** @description The version to send in If-Match when changing it. */
            etag: string;
            /** @description Its store is archived: it can only be disabled, to free its plan place. */
            storeArchived: boolean;
        };
        /**
         * @description Where a device is in its life: waiting to pair, in use, or switched off.
         * @enum {unknown}
         */
        DeviceStatus: "unpaired" | "active" | "disabled";
        /**
         * @description The kind of in-store device (D1.12b): the POS and kiosk apps aren't built in v1, but their records are.
         * @enum {unknown}
         */
        DeviceType: "pos" | "kiosk";
        /** @description Email across tenants. */
        EmailHealthResponse: {
            /**
             * Format: int32
             * @description Emails waiting to be sent.
             */
            pending: number;
            /**
             * Format: int32
             * @description Emails queued in the last 24 hours that were sent.
             */
            sent: number;
            /**
             * Format: int32
             * @description Emails queued in the last 24 hours that were given up on.
             */
            failed: number;
        };
        /**
         * @description The code in a problem's `code` field (D5.8). The general request.* and server.* codes can come with other statuses of the same kind than the one listed:
         *
         *     - `request.malformed_json` (400): The request body is not valid JSON for this endpoint.
         *     - `request.invalid` (400): One or more fields are invalid
         *     - `request.unauthenticated` (401): Sign in required
         *     - `request.forbidden` (403): Forbidden
         *     - `request.not_found` (404): Not found
         *     - `request.conflict` (409): Change failed
         *     - `request.rate_limited` (429): Too many requests
         *     - `request.rejected` (400): Request not accepted
         *     - `server.error` (500): Something went wrong
         *     - `request.precondition_required` (428): Send the version you changed
         *     - `request.precondition_failed` (412): Changed by someone else
         *     - `idempotency.key_required` (400): Send an idempotency key
         *     - `idempotency.key_reused` (409): Key already used for another request
         *     - `idempotency.in_progress` (409): Still working on this request
         *     - `permission.denied` (403): Permission denied
         *     - `permission.all_stores_required` (403): All stores required
         *     - `performance.running` (409): Another run is in progress
         *     - `auth.sign_in_failed` (401): Sign-in failed
         *     - `auth.second_factor_failed` (401): Sign-in failed
         *     - `auth.mfa_setup_required` (403): Set up MFA first
         *     - `auth.step_up_required` (403): Confirm it's you
         *     - `auth.demo_persona` (403): Not available for demo accounts
         *     - `mfa.demo_persona` (403): Not available for demo accounts
         *     - `mfa.authenticator_on` (409): Authenticator already on
         *     - `mfa.code_invalid` (400): Code not accepted
         *     - `mfa.off` (409): MFA is off
         *     - `mfa.required_by_tenant` (409): MFA required
         *     - `mfa.passkey_limit` (409): Passkey limit reached
         *     - `mfa.passkey_invalid` (400): Passkey not added
         *     - `csrf.origin_refused` (403): Request refused
         *     - `csrf.token_invalid` (403): Request refused
         *     - `invite.invalid` (400): Invite not valid
         *     - `invite.wrong_account` (403): Invite is for another account
         *     - `invite.already_member` (409): Already a member
         *     - `invite.pending` (409): Invite already sent
         *     - `permission.grant_refused` (403): Can't give that access
         *     - `password.reset_invalid` (400): Reset link not valid
         *     - `demo.action_blocked` (403): Not available in the demo
         *     - `demo.restaurants_full` (409): All demo places are in use
         *     - `demo.restaurant_used` (409): You've had your restaurant
         *     - `tenant.own_database` (409): Restaurant has its own database
         *     - `tenant.read_only` (409): Restaurant is read-only
         *     - `tenant.slug_taken` (409): Slug taken
         *     - `store.slug_taken` (409): Slug taken
         *     - `staff.own_account` (409): Not on your own account
         *     - `support.session_active` (409): Support session already open
         *     - `support.read_only` (403): Support session is read-only
         *     - `support.handoff_invalid` (400): Support link no longer works
         *     - `plan.limit_reached` (409): Plan limit reached
         *     - `feature.off` (409): Feature switched off
         *     - `member.last_owner` (409): Last Owner
         *     - `member.ownership_refused` (409): Can't change ownership
         *     - `menu.limit_reached` (409): Menu limit reached
         *     - `tenant.currency_in_use` (409): Currency in use
         *     - `checkout.total_changed` (409): Total changed
         *     - `checkout.not_orderable` (409): Order can't be placed
         *     - `checkout.pickup_time_gone` (409): Pickup time not available
         *     - `checkout.table_code_invalid` (409): Table code not valid
         *     - `checkout.already_paid` (409): Already paid
         *     - `checkout.total_too_small` (409): Total too small
         *     - `checkout.payment_unavailable` (503): Payments not available
         *     - `checkout.order_limit_reached` (409): No more orders today
         *     - `order.moved` (409): Order already moved
         *     - `order.step_refused` (409): Order can't get that status
         *     - `order.payment_started` (409): Order is being paid
         *     - `order.not_refundable` (409): Order can't be refunded
         *     - `customer.order_under_way` (409): Customer has an order under way
         * @enum {string}
         */
        ErrorCode: "request.malformed_json" | "request.invalid" | "request.unauthenticated" | "request.forbidden" | "request.not_found" | "request.conflict" | "request.rate_limited" | "request.rejected" | "server.error" | "request.precondition_required" | "request.precondition_failed" | "idempotency.key_required" | "idempotency.key_reused" | "idempotency.in_progress" | "permission.denied" | "permission.all_stores_required" | "performance.running" | "auth.sign_in_failed" | "auth.second_factor_failed" | "auth.mfa_setup_required" | "auth.step_up_required" | "auth.demo_persona" | "mfa.demo_persona" | "mfa.authenticator_on" | "mfa.code_invalid" | "mfa.off" | "mfa.required_by_tenant" | "mfa.passkey_limit" | "mfa.passkey_invalid" | "csrf.origin_refused" | "csrf.token_invalid" | "invite.invalid" | "invite.wrong_account" | "invite.already_member" | "invite.pending" | "permission.grant_refused" | "password.reset_invalid" | "demo.action_blocked" | "demo.restaurants_full" | "demo.restaurant_used" | "tenant.own_database" | "tenant.read_only" | "tenant.slug_taken" | "store.slug_taken" | "staff.own_account" | "support.session_active" | "support.read_only" | "support.handoff_invalid" | "plan.limit_reached" | "feature.off" | "member.last_owner" | "member.ownership_refused" | "menu.limit_reached" | "tenant.currency_in_use" | "checkout.total_changed" | "checkout.not_orderable" | "checkout.pickup_time_gone" | "checkout.table_code_invalid" | "checkout.already_paid" | "checkout.total_too_small" | "checkout.payment_unavailable" | "checkout.order_limit_reached" | "order.moved" | "order.step_refused" | "order.payment_started" | "order.not_refundable" | "customer.order_under_way";
        /** @description A feature and whether the tenant has it. */
        FeatureResponse: {
            /** @description The feature's key, such as `devices`. */
            key: string;
            /** @description Whether it is on. */
            enabled: boolean;
        };
        HttpValidationProblemDetails: {
            type?: null | string;
            title?: null | string;
            /** Format: int32 */
            status?: null | number;
            detail?: null | string;
            instance?: null | string;
            errors?: {
                [key: string]: string[];
            };
        };
        InviteLookupResponse: {
            email: string;
            displayName: string;
            /** Format: date-time */
            expiresAt: unknown;
            accountExists: boolean;
        };
        InviteTokenRequest: {
            token: string;
        };
        /** @description A job's newest run. */
        JobResponse: {
            /** @description The job's name. */
            job: string;
            /** @description How the run went, or that it is still running. */
            status: components["schemas"]["JobRunStatus"];
            /**
             * Format: date-time
             * @description When it started.
             */
            startedAt: unknown;
            /**
             * Format: date-time
             * @description When it ended, if known.
             */
            endedAt: unknown;
            /**
             * Format: int32
             * @description How often the job runs.
             */
            intervalSeconds: number;
            /** @description Whether the next run should have started by now. */
            late: boolean;
        };
        /** @enum {unknown} */
        JobRunStatus: "running" | "succeeded" | "failed" | "stopped";
        JsonElement: unknown;
        /**
         * @description The tax market a tenant trades in.
         * @enum {unknown}
         */
        Market: "us" | "au";
        /** @description A tenant's members, Owners first. */
        MemberListResponse: {
            /** @description The members. */
            members: components["schemas"]["MemberResponse"][];
        };
        /** @description One member of a tenant. */
        MemberResponse: {
            /**
             * Format: uuid
             * @description The membership's id.
             */
            membershipId: string;
            /**
             * Format: uuid
             * @description The account's id; none until they join.
             */
            userId: null | string;
            /** @description The name the team sees. */
            displayName: string;
            /** @description The account's email, or the invite's. */
            email: null | string;
            /** @description The role's name. */
            role: string;
            /** @description The role is Owner. */
            isOwner: boolean;
            /** @description Joined, invited, or invited with a link that ran out. */
            status: components["schemas"]["MemberStatus"];
            /** @description The account is locked. */
            isLocked: boolean;
            /** @description The account has MFA on. */
            mfaEnabled: boolean;
            /** @description A shared demo account. */
            isDemoPersona: boolean;
        };
        /**
         * @description Whether a member has joined, has an open invite, or has an invite that ran out.
         * @enum {unknown}
         */
        MemberStatus: "active" | "invited" | "inviteExpired";
        /**
         * @description A way to give the second factor.
         * @enum {unknown}
         */
        MfaMethod: "authenticator" | "recoveryCode" | "passkey";
        /** @description Your MFA methods. */
        MfaStatusResponse: {
            /** @description Whether an authenticator app is on. */
            authenticator: boolean;
            /**
             * Format: int32
             * @description How many unused recovery codes you have.
             */
            recoveryCodesLeft: number;
            /** @description Your passkeys, oldest first. */
            passkeys: components["schemas"]["PasskeyResponse"][];
            /** @description Whether this restaurant requires MFA for all staff. */
            requiredByTenant: boolean;
        };
        /** @description Database migrations. */
        MigrationsHealthResponse: {
            /**
             * Format: int32
             * @description How many are in.
             */
            applied: number;
            /** @description The newest one that is in. */
            latest: null | string;
            /** @description Those this API version knows that aren't in. */
            pending: string[];
        };
        /** @description The outbox. */
        OutboxHealthResponse: {
            /**
             * Format: int32
             * @description Messages not handled yet.
             */
            pending: number;
            /**
             * Format: int32
             * @description The age of the oldest one; 0 when none wait.
             */
            lagSeconds: number;
            /**
             * Format: int32
             * @description Messages given up on.
             */
            dead: number;
        };
        /** @description Who to invite as an Owner. */
        OwnerInviteRequest: {
            /** @description One plain address, with no display name or spaces. */
            email: string;
            /** @description The name the team sees, on one line. */
            displayName: string;
        };
        /** @description Whose ownership moves to whom. */
        OwnershipTransferRequest: {
            /**
             * Format: uuid
             * @description The Owner who becomes a Manager.
             */
            fromMembershipId: string;
            /**
             * Format: uuid
             * @description The member, already joined, who becomes an Owner.
             */
            toMembershipId: string;
        };
        /** @description A passkey just added. */
        PasskeyAddedResponse: {
            /** @description The passkey. */
            passkey: components["schemas"]["PasskeyResponse"];
            /** @description 10 new recovery codes when the account had none, shown only this once; otherwise empty. */
            recoveryCodes: string[];
        };
        /** @description One of your passkeys. */
        PasskeyResponse: {
            /** @description The credential's id, base64url-encoded. */
            id: string;
            /** @description The name you gave it. */
            name: string;
            /**
             * Format: date-time
             * @description When it was added.
             */
            createdAt: unknown;
        };
        /** @description A passkey, as navigator.credentials.get returned it. */
        PasskeySignInRequest: {
            /** @description The PublicKeyCredential, serialised with toJSON(). */
            credential: components["schemas"]["JsonElement"];
        };
        PasswordResetRequest: {
            email: string;
        };
        /**
         * @description Whether a payment account takes test payments or real ones.
         * @enum {unknown}
         */
        PaymentMode: "test" | "live";
        /** @description The plans, smallest first. */
        PlanListResponse: {
            plans: components["schemas"]["PlanResponse"][];
        };
        /** @description A plan and its limits. */
        PlanResponse: {
            /** @description The plan's key, such as `standard`. */
            key: string;
            /** @description The plan's name. */
            name: string;
            /**
             * Format: int32
             * @description How many active stores it allows.
             */
            maxStores: number;
            /**
             * Format: int32
             * @description How many people it allows, open invites included.
             */
            maxStaff: number;
            /**
             * Format: int32
             * @description How many devices it allows.
             */
            maxDevices: number;
        };
        /** @description A tenant's devices. */
        PlatformDeviceListResponse: {
            /** @description Every POS terminal and kiosk, by store and name. */
            devices: components["schemas"]["DeviceResponse"][];
        };
        /** @description How the platform is doing. */
        PlatformHealthResponse: {
            /**
             * Format: date-time
             * @description When these numbers were read.
             */
            checkedAt: unknown;
            /** @description Each job's newest run, by name. */
            jobs: components["schemas"]["JobResponse"][];
            /** @description Runs of the last 7 days that failed or were cut short, newest first, at most 20. */
            problemRuns: components["schemas"]["ProblemRunResponse"][];
            /** @description Messages waiting to be handled. */
            outbox: components["schemas"]["OutboxHealthResponse"];
            /** @description Queued email, across tenants. */
            email: components["schemas"]["EmailHealthResponse"];
            /** @description Which database migrations are in. */
            migrations: components["schemas"]["MigrationsHealthResponse"];
            /** @description The limits and how often each refused a request. */
            rateLimits: components["schemas"]["RateLimitsResponse"];
            /** @description Whether backups run. */
            backups: components["schemas"]["BackupStatus"];
        };
        /** @description A platform payment account as platform staff see it: where its keys are kept, never the keys. */
        PlatformPaymentAccountResponse: {
            /** @description The market the account serves. */
            market: components["schemas"]["Market"];
            /** @description The payment provider. */
            provider: string;
            /** @description The account's id at the provider. */
            providerAccountId: string;
            /** @description Test or live payments. */
            mode: components["schemas"]["PaymentMode"];
            /** @description The account's default ISO 4217 code. */
            currency: string;
            /** @description The provider API version the platform is pinned to. */
            apiVersion: string;
            /** @description The configuration key the secret API key is kept under. */
            secretKeyRef: string;
            /** @description The configuration key the webhook signing secret is kept under. */
            webhookSecretRef: string;
        };
        /** @description A tenant's payment account and its stores' payment settings. */
        PlatformPaymentSettingsResponse: {
            /** @description The platform account for the tenant's market. */
            account: components["schemas"]["PlatformPaymentAccountResponse"];
            /** @description The tenant's currency, which amounts such as the delivery fee are in. */
            currency: string;
            /** @description What the demo does with payments. */
            notice: string;
            /** @description Each store's settings, by name. */
            stores: components["schemas"]["StorePaymentSettingsResponse"][];
        };
        /** @description The signed-in platform session. */
        PlatformSessionResponse: {
            /** @description The account's email. */
            email: string;
            /** @description The name shown for the account. */
            displayName: string;
            /** @description Whether MFA must still be set up. */
            mfaSetupRequired: boolean;
            /**
             * Format: date-time
             * @description When the session ends however active it stays; it also ends after 30 minutes without use.
             */
            expiresAt: unknown;
            /**
             * Format: date-time
             * @description Until when risky actions are allowed without stepping up again; null before MFA is given.
             */
            stepUpUntil: unknown;
            /** @description Whether this is a temporary demo admin, who can look around but not create tenants. */
            isDemo: boolean;
        };
        /** @description A platform session started. */
        PlatformSignInResponse: {
            /** @description The account has no MFA yet: until an authenticator app is confirmed, only MFA setup, the session and sign-out work. */
            mfaSetupRequired: boolean;
        };
        ProblemDetails: {
            type?: null | string;
            title?: null | string;
            /** Format: int32 */
            status?: null | number;
            detail?: null | string;
            instance?: null | string;
        };
        /** @description A run that failed or was cut short. */
        ProblemRunResponse: {
            /**
             * Format: uuid
             * @description The run.
             */
            id: string;
            /** @description The job's name. */
            job: string;
            /** @description Failed, or stopped: the worker stopped first, or the end couldn't be recorded. */
            status: components["schemas"]["JobRunStatus"];
            /**
             * Format: date-time
             * @description When it started.
             */
            startedAt: unknown;
            /** @description What went wrong; null for demo admins and stopped runs. */
            error: null | string;
        };
        /** @description A limit on requests from one client address. */
        RateLimitResponse: {
            /** @description The limit's name. */
            limit: string;
            /**
             * Format: int32
             * @description Requests allowed each minute, if it has a limit per minute.
             */
            perMinute: null | number;
            /**
             * Format: int32
             * @description Requests allowed each hour, if it has a limit per hour.
             */
            perHour: null | number;
            /**
             * Format: int64
             * @description How many requests it refused.
             */
            rejected: number;
            /**
             * Format: int32
             * @description How many may be open at the same time, if that is what it limits.
             */
            atOnce?: null | number;
            /**
             * Format: int32
             * @description How many are allowed each day, if it has a limit per day.
             */
            perDay?: null | number;
        };
        /** @description The rate limits. */
        RateLimitsResponse: {
            /**
             * Format: date-time
             * @description When this API instance started counting refused requests.
             */
            countedSince: unknown;
            /** @description Each limit. */
            limits: components["schemas"]["RateLimitResponse"][];
        };
        /** @description Recovery codes, shown only this once; each works once in place of a second factor. */
        RecoveryCodesResponse: {
            /** @description The codes; empty when the account kept the ones it had. */
            recoveryCodes: string[];
        };
        /** @description An authenticator code or a recovery code, exactly one of them. */
        SecondFactorRequest: {
            /** @description The 6-digit code the authenticator app shows now. */
            code?: null | string;
            /** @description One of the account's recovery codes, such as `ABCDE-12345`; each works once. */
            recoveryCode?: null | string;
        };
        /** @description The password was right; the account has MFA, so a second factor is needed within 5 minutes. */
        SecondFactorRequiredResponse: {
            /** @description The ways this account can give it. `passkey` means signing in with a passkey instead. */
            methods: components["schemas"]["MfaMethod"][];
        };
        /** @description Your live sessions in this restaurant, most recently active first. */
        SessionListResponse: {
            /** @description The sessions. */
            sessions: components["schemas"]["SessionResponse"][];
        };
        /** @description One of your sessions. */
        SessionResponse: {
            /**
             * Format: uuid
             * @description The session's id.
             */
            id: string;
            /** @description The browser and system it was signed in from, such as "Chrome on Windows". */
            device: string;
            /**
             * Format: date-time
             * @description When it was signed in.
             */
            signedInAt: unknown;
            /**
             * Format: date-time
             * @description When it last made a request, to within a few minutes.
             */
            lastActiveAt: unknown;
            /**
             * Format: date-time
             * @description When it ends however active it stays.
             */
            expiresAt: unknown;
            /** @description Whether it is the session making this request. */
            isCurrent: boolean;
        };
        /** @description An email and password to sign in with. */
        SignInRequest: {
            email: string;
            password: string;
        };
        /** @description The session a sign-in started. */
        SignInResponse: {
            /**
             * Format: uuid
             * @description The session's id, as "Your sessions" lists it.
             */
            sessionId: string;
            /**
             * Format: date-time
             * @description When the session ends however active it stays; it also ends after 12 hours without use.
             */
            expiresAt: unknown;
            /** @description The restaurant requires MFA and the account has none: until it adds a method under /api/auth/mfa, every other endpoint answers 403 `auth.mfa_setup_required`. */
            mfaSetupRequired: boolean;
        };
        /** @description Platform staff. */
        StaffListResponse: {
            /** @description Each account, by name. */
            staff: components["schemas"]["StaffMemberResponse"][];
        };
        /** @description A member of platform staff. */
        StaffMemberResponse: {
            /**
             * Format: uuid
             * @description The account.
             */
            id: string;
            /** @description Their name. */
            displayName: string;
            /** @description Their email. */
            email: string;
            /** @description Whether MFA is set up; until then they can only set it up. */
            mfaEnabled: boolean;
            /** @description Whether a colleague has suspended them. */
            isSuspended: boolean;
            /** @description Whether this is the signed-in person. */
            isYou: boolean;
        };
        /** @description A support session to start. */
        StartSupportSessionRequest: {
            /**
             * Format: uuid
             * @description The tenant to help.
             */
            tenantId: string;
            /** @description Why, such as a ticket number: up to 500 characters. The tenant sees it. In a shared demo restaurant, where other visitors see it too: up to 40, without links, contact details, markup or bad language. */
            reason: string;
        };
        /** @description A tenant's stores, by name. */
        StoreListResponse: {
            stores: components["schemas"]["StoreResponse"][];
        };
        /** @description How one store takes payment. */
        StorePaymentSettingsResponse: {
            /**
             * Format: uuid
             * @description The store.
             */
            storeId: string;
            /** @description The store's name. */
            storeName: string;
            /** @description The storefront takes cards. */
            webCard: boolean;
            /** @description The storefront takes wallets such as Apple Pay and Google Pay. */
            webWallets: boolean;
            /** @description POS terminals take cash. */
            posCash: boolean;
            /** @description POS terminals take cards on a reader. */
            posCard: boolean;
            /** @description Kiosks take cards on a reader. */
            kioskCard: boolean;
            /** @description Customers are offered a tip. */
            tipsEnabled: boolean;
            /** @description The tip choices, as whole percents. */
            tipPercentages: number[];
            /**
             * Format: int64
             * @description The delivery fee in minor units of the restaurant's currency.
             */
            deliveryFeeMinor: number;
            surcharge: null | components["schemas"]["StoreSurchargeResponse"];
            /** @description Whether anyone has saved settings for the store; until then these are the defaults. */
            saved: boolean;
            /** @description The value to send in If-Match to change them. */
            etag: string;
        };
        /** @description One store as platform staff see it. */
        StoreResponse: {
            /**
             * Format: uuid
             * @description The store's id.
             */
            id: string;
            /** @description Its path on the tenant's host; it can't change. */
            slug: string;
            /** @description The store's name. */
            name: string;
            /** @description Its IANA time zone. */
            timeZone: string;
            /** @description The tax rules it sells under. */
            taxMarket: components["schemas"]["Market"];
            /** @description Active, or inactive when it doesn't take orders. */
            status: components["schemas"]["StoreStatus"];
            /** @description The store's version, for If-Match. */
            etag: string;
        };
        /**
         * @description Whether a store takes orders. Archiving a store is separate: an archived store is removed.
         * @enum {unknown}
         */
        StoreStatus: "active" | "inactive";
        /** @description A surcharge on Sundays, listed holidays or both (D10.5). The store's tax settings say whether it is taxed. */
        StoreSurchargeResponse: {
            /** @description What customers and receipts see. */
            name: string;
            /**
             * Format: double
             * @description What it adds to the items, in percent.
             */
            percent: number;
            /** @description Whether it applies every Sunday. */
            onSundays: boolean;
            /** @description The holidays it applies on, earliest first, on the store's calendar. */
            dates: string[];
        };
        /** @description A one-time link into the tenant's back office. */
        SupportHandoffResponse: {
            /** @description Open it within 60 seconds; the code is in the fragment, so it doesn't reach server logs. */
            url: string;
        };
        /** @description Open support sessions. */
        SupportSessionListResponse: {
            /** @description Each session, oldest first. */
            sessions: components["schemas"]["SupportSessionResponse"][];
        };
        /** @description An open support session. */
        SupportSessionResponse: {
            /**
             * Format: uuid
             * @description The session.
             */
            id: string;
            /**
             * Format: uuid
             * @description The tenant it is in.
             */
            tenantId: string;
            /** @description The tenant's name. */
            tenantName: string;
            /** @description Whether it is one of the demo's shared restaurants, where a reason is short and filtered. */
            isTenantSeeded: boolean;
            /** @description Who started it. */
            adminName: string;
            /** @description Whether the signed-in person started it. */
            isYours: boolean;
            /** @description Why, in their words. */
            reason: string;
            /**
             * Format: date-time
             * @description When it started.
             */
            startedAt: unknown;
            /**
             * Format: date-time
             * @description When it ends however active it stays; it also ends after 15 minutes without use.
             */
            expiresAt: unknown;
            /** @description Whether its admin has allowed it to make changes. */
            changesAllowed: boolean;
        };
        /** @description The code from the admin app's link. */
        SupportSignInRequest: {
            /** @description The `code` from the link's fragment. */
            code: string;
        };
        /** @description A host name a tenant is served at. */
        TenantHostResponse: {
            /** @description The host name. */
            host: string;
            /** @description The host its links and emails use. */
            isPrimary: boolean;
        };
        /** @description Every tenant that isn't deleted, by name. */
        TenantListResponse: {
            /** @description The tenants. */
            tenants: components["schemas"]["TenantSummaryResponse"][];
        };
        /** @description A tenant's plan, what it uses and its features. */
        TenantPlanResponse: {
            /** @description The plan and its limits. */
            plan: components["schemas"]["PlanResponse"];
            /**
             * Format: int32
             * @description How many active stores the tenant has.
             */
            stores: number;
            /**
             * Format: int32
             * @description How many people it has, open invites included.
             */
            staff: number;
            /**
             * Format: int32
             * @description How many of its devices aren't disabled.
             */
            devices: number;
            /** @description Every feature and whether it is on. */
            features: components["schemas"]["FeatureResponse"][];
            /** @description The tenant's version, for If-Match. */
            etag: string;
        };
        /** @description One tenant as platform staff see it. */
        TenantResponse: {
            /**
             * Format: uuid
             * @description The tenant's id.
             */
            id: string;
            /** @description The tenant's slug, its host label; it can't change. */
            slug: string;
            /** @description The restaurant's name. */
            name: string;
            /** @description The tax market. */
            market: components["schemas"]["Market"];
            /** @description The ISO 4217 code its amounts are in. */
            currency: string;
            /** @description Its IANA time zone. */
            timeZone: string;
            /** @description Active or suspended. */
            status: components["schemas"]["TenantStatus"];
            /** @description One of the demo's shared restaurants: it can't be suspended or deleted, or change market or currency. */
            isSeeded: boolean;
            /** @description A demo admin's own restaurant, which only the platform's own staff can suspend or reactivate. */
            isVisitors: boolean;
            /**
             * Format: int32
             * @description How many stores it has, archived ones not counted; `null` when its data is in a database of its own.
             */
            storeCount: null | number;
            /** @description The host names it is served at, the primary one first. */
            hosts: components["schemas"]["TenantHostResponse"][];
            /**
             * Format: date-time
             * @description When it was created.
             */
            createdAt: unknown;
            /** @description The tenant's version, for If-Match. */
            etag: string;
        };
        /**
         * @description Whether a tenant can trade.
         * @enum {unknown}
         */
        TenantStatus: "active" | "suspended" | "deleted";
        /** @description One tenant in the list. */
        TenantSummaryResponse: {
            /**
             * Format: uuid
             * @description The tenant's id.
             */
            id: string;
            /** @description The tenant's slug, its host label. */
            slug: string;
            /** @description The restaurant's name. */
            name: string;
            /** @description Active or suspended. */
            status: components["schemas"]["TenantStatus"];
            /** @description The tax market. */
            market: components["schemas"]["Market"];
            /** @description One of the demo's shared restaurants. */
            isSeeded: boolean;
            /**
             * Format: int32
             * @description How many stores it has, archived ones not counted; `null` when its data is in a database of its own.
             */
            storeCount: null | number;
            /** @description The tenant's version, for If-Match. */
            etag: string;
        };
        /** @description A store's new time zone and tax market; send both. */
        UpdateStoreRequest: {
            /** @description An IANA time zone, such as `America/New_York`. */
            timeZone: string;
            /** @description The tax market: US, or AU for Australia and New Zealand. */
            taxMarket: components["schemas"]["Market"];
        };
        /** @description A tenant's new plan and features; send both. */
        UpdateTenantPlanRequest: {
            /** @description The plan's key. */
            plan: string;
            /** @description The features to leave on; every other one is switched off. */
            features: string[];
        };
        /** @description A tenant's new name, market, currency and time zone; send them all. */
        UpdateTenantRequest: {
            /** @description The restaurant's name. */
            name: string;
            /** @description The tax market: US, or AU for Australia and New Zealand. */
            market: components["schemas"]["Market"];
            /** @description USD for the US market; AUD or NZD for AU. */
            currency: string;
            /** @description An IANA time zone, such as `America/New_York`. */
            timeZone: string;
        };
        /** @description An account as platform staff see it, with no secrets. */
        UserAccountResponse: {
            /**
             * Format: uuid
             * @description The account's id.
             */
            id: string;
            /** @description The account's email. */
            email: string;
            /** @description A shared demo account, which staff can't lock, reset or sign out. */
            isDemoPersona: boolean;
            /** @description Locked by staff or by failed sign-ins. */
            isLocked: boolean;
            /** @description MFA is on. */
            mfaEnabled: boolean;
            /** @description The tenants the person belongs to. */
            memberships: components["schemas"]["UserMembershipResponse"][];
        };
        /** @description One of an account's memberships. */
        UserMembershipResponse: {
            /**
             * Format: uuid
             * @description The tenant's id.
             */
            tenantId: string;
            /** @description The tenant's slug. */
            tenantSlug: string;
            /** @description The restaurant's name. */
            tenantName: string;
            /**
             * Format: uuid
             * @description The membership's id.
             */
            membershipId: string;
            /** @description The name the team sees. */
            displayName: string;
            /** @description The role's name. */
            role: string;
            /** @description The role is Owner. */
            isOwner: boolean;
        };
        /** @description A way into a visitor's own restaurant. */
        VisitorRestaurantLinkResponse: {
            /** @description Works for a minute. Add `&amp;to=manage` for the back office. */
            url: string;
        };
        /** @description A visitor's own restaurant. */
        VisitorRestaurantResponse: {
            /**
             * Format: uuid
             * @description Its tenant id.
             */
            tenantId: string;
            /** @description Its name. */
            name: string;
            /** @description Its address, which opens only through a link from here. */
            host: string;
            /** @description Active or suspended. */
            status: components["schemas"]["TenantStatus"];
            /** @description Whether its set-up is finished. */
            isReady: boolean;
            /**
             * Format: date-time
             * @description When it is deleted at the latest: two hours without a visit end it sooner.
             */
            endsAt: unknown;
        };
        /** @description What a demo admin can do about a restaurant of their own. */
        VisitorRestaurantStatusResponse: {
            /** @description Whether sending a new one would work: a place is free and you have none, or yours isn't finished. */
            canCreate: boolean;
            /**
             * Format: int32
             * @description How many of the demo's places are free.
             */
            freePlaces: number;
            restaurant: null | components["schemas"]["VisitorRestaurantResponse"];
        };
    };
    responses: never;
    parameters: never;
    requestBodies: never;
    headers: never;
    pathItems: never;
}
export type $defs = Record<string, never>;
export type operations = Record<string, never>;
