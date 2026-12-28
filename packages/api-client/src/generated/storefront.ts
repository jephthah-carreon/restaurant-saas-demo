// Generated from apps/api/openapi by openapi-typescript. Run `pnpm api-client:generate`; don't edit.

export interface paths {
    "/api/storefront/stores": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The restaurant's stores
         * @description The stores that take orders, by name. It has an ETag for If-None-Match.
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
                        /** @description The version to send in If-None-Match when reading it again. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["StorefrontStoresResponse"];
                    };
                };
                /** @description Not Modified */
                304: {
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
    "/api/storefront/tables/lookup": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * The table a QR code stands on
         * @description Send the token from the code's link. It goes in the body, so it never stands in a log of addresses. A changed or replaced code finds nothing.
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
                    "application/json": components["schemas"]["FindTableRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["FoundTableResponse"];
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
    "/api/storefront/orders/tracking": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Where an order is
         * @description Send the token from the order's private link. It goes in the body, so it never stands in a log of addresses. The answer has no personal details: people pass links on.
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
                    "application/json": components["schemas"]["TrackOrderRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["TrackedOrderResponse"];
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
    "/api/storefront/{storeSlug}/menu": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * What a store sells now
         * @description Only what the store offers, at its own prices, with what is sold out marked. It has an ETag for If-None-Match.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeSlug: string;
                };
                cookie?: never;
            };
            requestBody?: never;
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        /** @description The version to send in If-None-Match when reading it again. */
                        ETag?: string;
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["StorefrontMenuResponse"];
                    };
                };
                /** @description Not Modified */
                304: {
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
    "/api/storefront/{storeSlug}/quote": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * What a cart costs now
         * @description Prices the cart at the store and creates nothing. A line that can't be ordered is named and left out of the amounts.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeSlug: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["QuoteRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["QuoteResponse"];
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
    "/api/storefront/{storeSlug}/checkout": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * What a customer can choose at checkout
         * @description The pickup times left today and who takes the payment. A demo also gives made-up details to start with, and a shared demo restaurant takes no others.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeSlug: string;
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
                        "application/json": components["schemas"]["CheckoutOptionsResponse"];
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
    "/api/storefront/{storeSlug}/orders/payment": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * How to pay an order placed earlier
         * @description Send the order's token. A browser keeps only that one, and asks here again for what the payment form needs.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeSlug: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["FindOrderPaymentRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["OrderPaymentResponse"];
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
                /** @description Not Found */
                404: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/problem+json": components["schemas"]["ProblemDetails"];
                    };
                };
                /** @description Service Unavailable */
                503: {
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
    "/api/storefront/{storeSlug}/orders": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Place an order
         * @description Prices the cart again, holds the pickup time and starts the payment. The order waits for that payment. A 409 checkout.total_changed or checkout.not_orderable has the new price in quote, and nothing was charged. Dine-in needs the token from the table's QR code; a changed or replaced one is a 409 checkout.table_code_invalid.
         */
        post: {
            parameters: {
                query?: never;
                header: {
                    /** @description A new UUID for each attempt the person makes; the same one when the app retries that attempt. */
                    "Idempotency-Key": string;
                };
                path: {
                    storeSlug: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["PlaceOrderRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["OrderPlacedResponse"];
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
                /** @description Service Unavailable */
                503: {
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
    "/api/storefront/{storeSlug}/test-payments": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Pay with the test provider
         * @description Takes no money: a card that is approved marks the order paid, as a real provider's webhook does. 404 where a real provider takes the payments.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeSlug: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["TestPaymentRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["TestPaymentResponse"];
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
}
export type webhooks = Record<string, never>;
export interface components {
    schemas: {
        AcceptInviteRequest: {
            token: string;
            password: string;
        };
        /** @description A new passkey, as navigator.credentials.create returned it. */
        AddPasskeyRequest: {
            /** @description The PublicKeyCredential, serialised with toJSON(). */
            credential: components["schemas"]["JsonElement"];
            /** @description A name to tell it apart, such as "Work laptop"; "Passkey" when left out. */
            name?: null | string;
        };
        /** @description A delivery address. */
        AddressRequest: {
            /** @description Street and number. Required. */
            line1: null | string;
            /** @description Flat, floor or building. */
            line2?: null | string;
            /** @description City or suburb. Required. */
            city: null | string;
            /** @description State or region. Required. */
            region: null | string;
            /** @description Required. */
            postalCode: null | string;
        };
        /** @description A new authenticator secret, inactive until a code from it is confirmed. */
        AuthenticatorSetupResponse: {
            /** @description The secret to type into the app, in lowercase groups of 4. */
            sharedKey: string;
            /** @description The same secret as an otpauth:// link, for a QR code. */
            authenticatorUri: string;
        };
        /** @description An item with its choices. */
        CartLineRequest: {
            /**
             * Format: uuid
             * @description The item. Required.
             */
            menuItemId?: null | string;
            /**
             * Format: int32
             * @description How many, from 1 to 50. Required.
             */
            quantity?: null | number;
            /** @description The options chosen, from all of the item's groups, up to 100. */
            optionIds?: null | string[];
            /** @description For a combo: the choices made for the items among its options. One without choices can be left out. Up to 100 parts, with up to 100 choices together. */
            parts?: null | components["schemas"]["CartPartRequest"][];
        };
        /** @description The choices made for an item in a combo. */
        CartPartRequest: {
            /**
             * Format: uuid
             * @description The combo's option that stands for the item; it must be in the line's optionIds. Required.
             */
            optionId?: null | string;
            /** @description The options chosen, from all of the item's own groups. */
            optionIds?: null | string[];
        };
        /** @description What a customer wants to order. Prices aren't part of it. */
        CartRequest: {
            orderType?: null | components["schemas"]["OrderType"];
            /** @description 1 to 20 lines. Required. */
            lines?: null | components["schemas"]["CartLineRequest"][];
            tip?: null | components["schemas"]["CartTipRequest"];
            /** @description A promo code, in any case; null for none. One that can't be used stops the order, and the quote says why. */
            promoCode?: null | string;
        };
        /** @description A tip: a percentage the store offers, or an amount. */
        CartTipRequest: {
            /**
             * Format: int32
             * @description One of the store's tip percentages.
             */
            percent?: null | number;
            amount?: null | components["schemas"]["Money"];
        };
        /** @description A delivery address. */
        CheckoutAddressResponse: {
            line1: string;
            line2: null | string;
            city: string;
            region: string;
            postalCode: string;
        };
        /** @description Who orders. */
        CheckoutContactResponse: {
            name: string;
            email: string;
            phone: string;
        };
        /** @description What a customer can choose at checkout. */
        CheckoutOptionsResponse: {
            /** @description The pickup times left today, in order. */
            pickupTimes: unknown[];
            sample: null | components["schemas"]["CheckoutSampleResponse"];
            /** @description The notes to choose from; null when customers write their own. */
            instructions: null | string[];
            /** @description Whether customers may enter their own details. If not, only the sample's are taken. */
            takesOwnDetails: boolean;
            payment: null | components["schemas"]["CheckoutPaymentResponse"];
        };
        /** @description What the payment form needs before there is an order. */
        CheckoutPaymentResponse: {
            /** @description Who takes the payment: `stripe`, or `test`, which takes no money. */
            provider: string;
            /** @description The provider's key for browsers; null when it needs none. */
            publicKey: null | string;
            /** @description Whether to offer wallets such as Apple Pay and Google Pay beside cards. */
            wallets: boolean;
        };
        /** @description A made-up customer. */
        CheckoutSampleResponse: {
            contact: components["schemas"]["CheckoutContactResponse"];
            address: components["schemas"]["CheckoutAddressResponse"];
        };
        /** @description A code from the authenticator app being set up. */
        ConfirmAuthenticatorRequest: {
            /** @description The 6-digit code the app shows now. */
            code: string;
        };
        ConfirmPasswordResetRequest: {
            token: string;
            newPassword: string;
        };
        /** @description Who orders. */
        ContactRequest: {
            /** @description The name to call out. Required. */
            name: null | string;
            /** @description Where the confirmation goes. Required. */
            email: null | string;
            /** @description Required. */
            phone: null | string;
        };
        /**
         * @description What an item suits or warns about.
         * @enum {unknown}
         */
        DietaryTag: "vegetarian" | "vegan" | "glutenFree" | "containsNuts" | "spicy";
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
        /** @description Asks how to pay an order placed earlier. */
        FindOrderPaymentRequest: {
            /** @description The order's token, as placing it was answered with. Required. */
            token: null | string;
        };
        /** @description Asks which table a code stands on. */
        FindTableRequest: {
            /** @description The token from the code's link. A wrong or missing one is answered with 404. */
            token?: null | string;
        };
        /** @description The table a code stands on. */
        FoundTableResponse: {
            /** @description The address of its store on the storefront. */
            storeSlug: string;
            /** @description What the store calls it. */
            name: string;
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
        /** @description One size of an image. The file never changes, so it can be cached for good. */
        ImageFileResponse: {
            /** @description Where to get it. */
            url: string;
            /**
             * Format: int32
             * @description Its width in pixels.
             */
            width: number;
            /**
             * Format: int32
             * @description Its height in pixels.
             */
            height: number;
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
        JsonElement: unknown;
        /** @enum {unknown} */
        LineProblem: "notOnMenu" | "soldOut" | "choiceNotOffered" | "choiceSoldOut" | "wrongChoices" | null;
        /**
         * @description What a menu item is.
         * @enum {unknown}
         */
        MenuItemKind: "standard" | "combo";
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
        /** @description An amount in one currency, exact to the cent. Every rounding of an amount happens here (D9.2). */
        Money: {
            /**
             * Format: int64
             * @description The amount in minor units, such as cents.
             */
            amount: number;
            /** @description The ISO 4217 code of the currency. */
            currency: string;
        };
        /**
         * @description What a line of an order is for. Charges are lines too, so one way of taxing covers everything (D9.4 (2)).
         * @enum {unknown}
         */
        OrderLineKind: "item" | "combo" | "comboPart" | "deliveryFee" | "surcharge";
        /** @description What the payment form needs. */
        OrderPaymentResponse: {
            /** @description Who takes the payment: `stripe`, or `test`, which takes no money. */
            provider: string;
            /** @description Lets this browser pay this order. */
            clientSecret: null | string;
            /** @description The provider's key for browsers; null when it needs none. */
            publicKey: null | string;
        };
        /** @description An order that waits for its payment. */
        OrderPlacedResponse: {
            /**
             * Format: int32
             * @description The number to call it by today.
             */
            number: number;
            /** @description Opens the order later, so only the customer should have it. */
            token: string;
            /** @description What to pay. */
            total: components["schemas"]["Money"];
            /** @description How to pay it. */
            payment: components["schemas"]["OrderPaymentResponse"];
        };
        /**
         * @description Why the order as a whole can't be placed.
         * @enum {unknown}
         */
        OrderProblem: "storeClosed" | "orderTypeOff" | "cartTooLarge" | "tipNotOffered" | "promoCodeNotUsable";
        /**
         * @description Where an order is on its way to the customer. The payment has a status of its own (D9.4 (5)).
         * @enum {unknown}
         */
        OrderStatus: "awaitingPayment" | "paid" | "preparing" | "ready" | "completed" | "outForDelivery" | "delivered" | "cancelled" | "expired";
        /**
         * @description How the customer gets the food.
         * @enum {unknown}
         */
        OrderType: "dineIn" | "pickup" | "delivery";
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
         * @description Where a payment is at the provider.
         * @enum {unknown}
         */
        PaymentState: "pending" | "processing" | "succeeded" | "cancelled" | "mismatched" | "unused";
        /** @description An order to place. The server works out what it costs. */
        PlaceOrderRequest: {
            cart: null | components["schemas"]["CartRequest"];
            total: null | components["schemas"]["Money"];
            contact: null | components["schemas"]["ContactRequest"];
            address?: null | components["schemas"]["AddressRequest"];
            /**
             * Format: date-time
             * @description One of the store's pickup times; null for as soon as possible.
             */
            pickupAt?: unknown;
            /** @description The token from the QR code on the table. Required for dine-in, and refused otherwise. */
            table?: null | string;
            /** @description A note for the kitchen or the courier. */
            instructions?: null | string;
            /** @description The token of an unpaid order that this one takes the place of. */
            replaces?: null | string;
            /**
             * Format: uuid
             * @description The Idempotency-Key of an order that was sent before and never answered: this one takes its place if it was placed.
             */
            replacesAttempt?: null | string;
        };
        ProblemDetails: {
            type?: null | string;
            title?: null | string;
            /** Format: int32 */
            status?: null | number;
            detail?: null | string;
            instance?: null | string;
        };
        /** @enum {unknown} */
        PromoProblem: "notFound" | "notStarted" | "ended" | "usedUp" | "belowMinimum" | null;
        /** @description A line of the cart at the store's prices. */
        QuoteLineResponse: {
            /**
             * Format: uuid
             * @description The item.
             */
            menuItemId: string;
            /** @description Its name; null when it isn't on the menu. */
            name: null | string;
            /**
             * Format: int32
             * @description How many.
             */
            quantity: number;
            /** @description Its choices, in menu order. A combo's choices that are items are in parts. */
            options: components["schemas"]["QuoteOptionResponse"][];
            /** @description The items a combo is made of, in menu order; empty for any other item. */
            parts: components["schemas"]["QuotePartResponse"][];
            /** @description One with its choices and parts; zero when the line has a problem. */
            unitPrice: components["schemas"]["Money"];
            /** @description All of them; zero when the line has a problem. */
            total: components["schemas"]["Money"];
            problem: null | components["schemas"]["LineProblem"];
        };
        /** @description A choice on a line. */
        QuoteOptionResponse: {
            /**
             * Format: uuid
             * @description The option.
             */
            id: string;
            /** @description Its name. */
            name: string;
            /** @description What it adds to one item; zero when it is a free choice. */
            price: components["schemas"]["Money"];
            /** @description Whether it is sold out, which stops the line. */
            isSoldOut: boolean;
        };
        /** @description An item in a combo. */
        QuotePartResponse: {
            /**
             * Format: uuid
             * @description The combo's option that stands for it.
             */
            optionId: string;
            /**
             * Format: uuid
             * @description The item.
             */
            menuItemId: string;
            /** @description What the combo calls it. */
            name: string;
            /** @description What choosing it adds to one combo; zero when it is a free choice. */
            price: components["schemas"]["Money"];
            /** @description Its own choices, in menu order. */
            options: components["schemas"]["QuoteOptionResponse"][];
            /** @description Whether it is sold out, which stops the line. */
            isSoldOut: boolean;
            problem: null | components["schemas"]["LineProblem"];
        };
        /** @description A promo code on the order. */
        QuotePromoResponse: {
            /** @description The code. */
            code: string;
            /** @description What it takes off the items; zero when it can't be used. */
            discount: components["schemas"]["Money"];
            minimum: null | components["schemas"]["Money"];
            problem: null | components["schemas"]["PromoProblem"];
        };
        /** @description A cart to price. */
        QuoteRequest: {
            /** @description The token of an unpaid order that the cart will take the place of, so its use of the promo code can be used again. */
            replaces?: null | string;
            /**
             * Format: uuid
             * @description The Idempotency-Key of an order that was sent and never answered: it may be placed and hold the code's use.
             */
            attempt?: null | string;
            orderType?: null | components["schemas"]["OrderType"];
            /** @description 1 to 20 lines. Required. */
            lines?: null | components["schemas"]["CartLineRequest"][];
            tip?: null | components["schemas"]["CartTipRequest"];
            /** @description A promo code, in any case; null for none. One that can't be used stops the order, and the quote says why. */
            promoCode?: null | string;
        };
        /** @description What a cart costs now. */
        QuoteResponse: {
            /** @description Whether the tax is inside the amounts, not on top of them. */
            pricesIncludeTax: boolean;
            /** @description The cart's lines, in order. */
            lines: components["schemas"]["QuoteLineResponse"][];
            /** @description The lines that can be ordered, added up. */
            subtotal: components["schemas"]["Money"];
            promo: null | components["schemas"]["QuotePromoResponse"];
            deliveryFee: null | components["schemas"]["Money"];
            surcharge: null | components["schemas"]["QuoteSurchargeResponse"];
            /** @description The tip. */
            tip: components["schemas"]["Money"];
            /** @description Each tax that applies. */
            taxes: components["schemas"]["QuoteTaxResponse"][];
            /** @description Every tax added up. */
            tax: components["schemas"]["Money"];
            /** @description What the customer pays. */
            total: components["schemas"]["Money"];
            /** @description What stops the order as a whole; a line's own problem is on the line. */
            problems: components["schemas"]["OrderProblem"][];
            /** @description Whether nothing stops the order. */
            canBePlaced: boolean;
            /** @description The tips the store offers; empty when it takes none. */
            tipPercentages: number[];
            /** @description Whether the restaurant has promo codes to enter. */
            takesPromoCodes: boolean;
        };
        /** @description A day or holiday surcharge on the order. */
        QuoteSurchargeResponse: {
            /** @description What receipts call it, with its percent. */
            name: string;
            /** @description What it adds, before any tax on top. */
            amount: components["schemas"]["Money"];
        };
        /** @description One tax on the order. */
        QuoteTaxResponse: {
            /** @description What receipts call it. */
            name: string;
            /**
             * Format: double
             * @description The rate as a fraction.
             */
            rate: number;
            /** @description The tax. */
            amount: components["schemas"]["Money"];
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
        /** @description A section of the menu. */
        StorefrontCategoryResponse: {
            /**
             * Format: uuid
             * @description The category's id.
             */
            id: string;
            /** @description Its name. */
            name: string;
            /** @description The items in it, in order. */
            itemIds: string[];
        };
        /** @description An item's picture in two sizes. */
        StorefrontImageResponse: {
            /** @description The one for lists. */
            small: components["schemas"]["ImageFileResponse"];
            /** @description The one to look at. */
            large: components["schemas"]["ImageFileResponse"];
        };
        /** @description Something the store sells. */
        StorefrontItemResponse: {
            /**
             * Format: uuid
             * @description The item's id.
             */
            id: string;
            /** @description Whether it is a combo, whose choices can be items with choices of their own. */
            kind: components["schemas"]["MenuItemKind"];
            /** @description Its name. */
            name: string;
            /** @description What it is; null for none. */
            description: null | string;
            /** @description The store's price before modifiers. */
            price: components["schemas"]["Money"];
            /** @description What it suits or warns about. */
            dietaryTags: components["schemas"]["DietaryTag"][];
            image: null | components["schemas"]["StorefrontImageResponse"];
            /** @description Whether it can't be ordered now, also when a choice it requires has too few options left. */
            isSoldOut: boolean;
            /** @description The choices it offers, in order. */
            modifierGroups: components["schemas"]["StorefrontModifierGroupResponse"][];
            /**
             * Format: uuid
             * @description The combo to offer instead, one of the items; null when there is none to be had with this item now.
             */
            mealComboId: null | string;
        };
        /** @description What a store sells now. */
        StorefrontMenuResponse: {
            /** @description What the restaurant is called. */
            restaurantName: string;
            /** @description The store. */
            store: components["schemas"]["StorefrontStoreResponse"];
            /** @description The orders it takes online; empty when it only shows its menu. */
            orderTypes: components["schemas"]["OrderType"][];
            /** @description The currency of every price on it. */
            currency: string;
            /** @description Whether the prices already hold the tax. */
            pricesIncludeTax: boolean;
            surcharge: null | components["schemas"]["StorefrontSurchargeResponse"];
            /** @description The categories that have something in them, in menu order. */
            categories: components["schemas"]["StorefrontCategoryResponse"][];
            /** @description Every item in a category, once. */
            items: components["schemas"]["StorefrontItemResponse"][];
            /** @description Every item that an option of a combo stands for, once. */
            parts: components["schemas"]["StorefrontPartResponse"][];
        };
        /** @description A choice to make on an item. */
        StorefrontModifierGroupResponse: {
            /**
             * Format: uuid
             * @description The group's id. Items can share a group, with other limits.
             */
            id: string;
            /** @description What to call it. */
            name: string;
            /**
             * Format: int32
             * @description The fewest options to choose on this item.
             */
            minSelections: number;
            /**
             * Format: int32
             * @description The most options to choose on this item; null for any number.
             */
            maxSelections: null | number;
            /**
             * Format: int32
             * @description How many choices are free before options add their price.
             */
            freeSelections: number;
            /** @description The options, in order. */
            options: components["schemas"]["StorefrontModifierOptionResponse"][];
        };
        /** @description One thing to choose. */
        StorefrontModifierOptionResponse: {
            /**
             * Format: uuid
             * @description The option's id.
             */
            id: string;
            /** @description Its name. */
            name: string;
            /** @description What it adds to the item's price at this store. */
            priceDelta: components["schemas"]["Money"];
            /** @description Whether it starts chosen; never when it is sold out. */
            isDefault: boolean;
            /** @description Whether it can't be chosen now. */
            isSoldOut: boolean;
            /**
             * Format: uuid
             * @description The item it stands for in a combo, one of the menu's parts; null for a plain choice.
             */
            partId: null | string;
        };
        /** @description An item as a part of a combo. Its own price isn't added; what its choices add is. */
        StorefrontPartResponse: {
            /**
             * Format: uuid
             * @description The item. It need not be on the menu by itself.
             */
            menuItemId: string;
            /** @description What it suits or warns about. */
            dietaryTags: components["schemas"]["DietaryTag"][];
            /** @description The choices it offers, in order. None of their options stands for an item. */
            modifierGroups: components["schemas"]["StorefrontModifierGroupResponse"][];
        };
        /** @description A store, and whether it is open. */
        StorefrontStoreResponse: {
            /** @description Its address on this host. */
            slug: string;
            /** @description Its name. */
            name: string;
            /** @description The IANA time zone its hours are in. */
            timeZone: string;
            /** @description Whether it is open now. */
            isOpen: boolean;
            /**
             * Format: date-time
             * @description When a closed store opens next; null when it is open or has no hours.
             */
            opensAt: unknown;
        };
        /** @description A restaurant and the stores that take orders. */
        StorefrontStoresResponse: {
            /** @description What the restaurant is called. */
            restaurantName: string;
            /** @description Its stores, by name. */
            stores: components["schemas"]["StorefrontStoreResponse"][];
        };
        /** @description A day or holiday surcharge while it applies. */
        StorefrontSurchargeResponse: {
            /** @description What the store calls it. */
            name: string;
            /**
             * Format: double
             * @description What it adds to the items, in percent.
             */
            percent: number;
        };
        /** @description The code from the admin app's link. */
        SupportSignInRequest: {
            /** @description The `code` from the link's fragment. */
            code: string;
        };
        /** @description What the test provider should do with a payment. */
        TestPaymentRequest: {
            /** @description The payment's client secret, as the order was answered with. Required. */
            clientSecret: null | string;
            /** @description Whether the made-up card is approved or declined; null only asks where the payment is. */
            approve?: null | boolean;
        };
        /** @description Where a test payment is. */
        TestPaymentResponse: {
            /** @description `succeeded`, `pending` after a decline, `cancelled`, or `unused` when the order no longer needed it and the money goes back. */
            state: components["schemas"]["PaymentState"];
        };
        /** @description A line of an order, as it was sold. */
        TrackedLineResponse: {
            /**
             * Format: uuid
             * @description The line.
             */
            id: string;
            /** @description What it is for. */
            kind: components["schemas"]["OrderLineKind"];
            /**
             * Format: uuid
             * @description The combo a part belongs to.
             */
            parentLineId: null | string;
            /** @description Its name when it was sold. */
            name: string;
            /**
             * Format: int32
             * @description How many.
             */
            quantity: number;
            /** @description The choices made for it. */
            options: string[];
            /** @description The price of all of them. A combo's includes its parts, whose own totals are their shares of it. */
            total: components["schemas"]["Money"];
        };
        /** @description An order as anyone with its link sees it. */
        TrackedOrderResponse: {
            /** @description The restaurant. */
            restaurantName: string;
            /** @description The store that makes it. */
            store: components["schemas"]["TrackedStoreResponse"];
            /**
             * Format: int32
             * @description What people call it by.
             */
            number: number;
            /** @description How the customer gets it. */
            type: components["schemas"]["OrderType"];
            /** @description Where it is. */
            status: components["schemas"]["OrderStatus"];
            /**
             * Format: date-time
             * @description When the customer wants to pick it up; null for as soon as possible.
             */
            pickupAt: unknown;
            /** @description The table it comes to; null for other types of order. */
            tableNumber: null | string;
            /** @description Every status it had, in order. */
            steps: components["schemas"]["TrackedStepResponse"][];
            /** @description What was sold, charges such as the delivery fee included. */
            lines: components["schemas"]["TrackedLineResponse"][];
            /** @description The items, before charges, discounts, tax and tip. */
            subtotal: components["schemas"]["Money"];
            /** @description All discounts together. */
            discount: components["schemas"]["Money"];
            /** @description The part of it that the store's staff gave after the order was placed. */
            staffDiscount: components["schemas"]["Money"];
            /** @description Each tax on the whole order that isn't zero. */
            taxes: components["schemas"]["TrackedTaxResponse"][];
            /** @description Whether the taxes are inside the amounts, not on top. */
            pricesIncludeTax: boolean;
            /** @description The tip. */
            tip: components["schemas"]["Money"];
            /** @description What the customer pays. */
            total: components["schemas"]["Money"];
            /** @description What the store gave back, or is giving back. */
            refunded: components["schemas"]["Money"];
            receipt: null | components["schemas"]["TrackedReceiptResponse"];
        };
        /** @description What the store's receipts said when the order was placed. */
        TrackedReceiptResponse: {
            /** @description Its title, such as Tax invoice. */
            title: string;
            /** @description What the tax number is called; null when there is none. */
            taxIdLabel: null | string;
            /** @description The store's tax number. */
            taxId: null | string;
        };
        /** @description A step in an order's life. */
        TrackedStepResponse: {
            /** @description The status it got. */
            status: components["schemas"]["OrderStatus"];
            /**
             * Format: date-time
             * @description When.
             */
            at: unknown;
        };
        /** @description The store that makes an order. */
        TrackedStoreResponse: {
            /** @description Its address on the storefront; null when it no longer sells there. */
            slug: null | string;
            /** @description Its name now. */
            name: string;
            /** @description The IANA time zone of its clock. */
            timeZone: string;
        };
        /** @description A tax on the whole order. */
        TrackedTaxResponse: {
            /** @description Its name on the receipt. */
            name: string;
            /** @description The tax. */
            amount: components["schemas"]["Money"];
        };
        /** @description Asks where an order is. */
        TrackOrderRequest: {
            /** @description The token from the order's link. A wrong or missing one is answered with 404. */
            token?: null | string;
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
