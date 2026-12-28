// Generated from apps/api/openapi by openapi-typescript. Run `pnpm api-client:generate`; don't edit.

export interface paths {
    "/api/backoffice/staff/invites": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Invite someone to join this restaurant
         * @description Adds the member and emails them a link, valid for 7 days and usable once, from this host. The role and stores must be within yours. A shared demo restaurant can't invite.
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
                    "application/json": components["schemas"]["InviteRequest"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["InviteResponse"];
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
    "/api/backoffice/me": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Your permissions and stores in this restaurant
         * @description Your effective permissions, your stores and a version that changes whenever either does, the features this restaurant has and, in a demo session, the personas you can switch to; in a support session, the Platform Support set in every store and when the session ends. The API decides every request itself; use this to show or hide what you can do. It can lag a role change by up to 30 seconds.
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
                        "application/json": components["schemas"]["MeResponse"];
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
    "/api/backoffice/audit": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The restaurant's audit log
         * @description Newest first, 50 a page by default. Filter by actor, action (or a prefix ending in a dot), entity, support session and time. Personal data shows as changed, without its values.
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
    "/api/backoffice/settings/security": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * This restaurant's security settings
         * @description Whether staff must use MFA, and whether you can change it; when you can't, the reason to show.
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
                        "application/json": components["schemas"]["SecuritySettingsResponse"];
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
        /**
         * Change this restaurant's security settings
         * @description Needs settings.write (the Owner, by default) and access to every store. Requiring MFA applies to each member at their next sign-in: members without MFA must set it up before doing anything else. Read-only in a shared demo restaurant.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["SecuritySettingsRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["SecuritySettingsResponse"];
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
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/backoffice/settings/customer-details": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * How long customer details are kept
         * @description How many days after an order was placed its customer's details are emptied, and whether you can change that.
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
                        "application/json": components["schemas"]["CustomerDetailsSettingsResponse"];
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
        /**
         * Change how long customer details are kept
         * @description Null keeps them. Otherwise a job empties older finished orders, and the customers with no other orders, as erasing a customer does. That can't be undone. Needs If-Match with the ETag read. Read-only in a shared demo restaurant.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["CustomerDetailsSettingsRequest"];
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
                        "application/json": components["schemas"]["CustomerDetailsSettingsResponse"];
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
    "/api/backoffice/settings/customer-details/preview": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * What keeping customer details for so long would empty
         * @description Counts the finished orders that are older already, which go within the hour once it is saved, and says when the next one goes.
         */
        get: {
            parameters: {
                query: {
                    keepDays: number;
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
                        "application/json": components["schemas"]["CustomerDetailsPreviewResponse"];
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
    "/api/backoffice/notices": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * This restaurant's notices
         * @description The latest 50, newest first: each support session that ended, with who, why, when and how, and up to 50 of the entries it made, newest first, changes before refused attempts. Needs audit.read in every store.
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
                        "application/json": components["schemas"]["NoticeListResponse"];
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
    "/api/backoffice/notices/{id}/read": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Dismiss a notice
         * @description Marks it read; marking it again changes nothing. Needs audit.read in every store.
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
    "/api/backoffice/devices": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * This restaurant's POS terminals and kiosks
         * @description The devices of the stores you work in, by store and name, with how many count against the plan and whether you can change them.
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
                        "application/json": components["schemas"]["DeviceListResponse"];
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
         * Add a POS terminal or kiosk
         * @description Adds an unpaired device to one of your stores; pair it to get its code. Refused when the plan has no room for another device. Read-only in a shared demo restaurant.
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
                    "application/json": components["schemas"]["AddDeviceRequest"];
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
                        "application/json": components["schemas"]["DeviceResponse"];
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
    "/api/backoffice/devices/{deviceId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Rename a device or change its settings
         * @description Needs If-Match with the device's ETag. allowCash applies to POS terminals and idleResetSeconds to kiosks; both are kept for either.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    deviceId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["UpdateDeviceRequest"];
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
                        "application/json": components["schemas"]["DeviceResponse"];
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
    "/api/backoffice/devices/{deviceId}/disable": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Disable a device
         * @description The device stops working and its pairing code with it; it no longer counts against the plan. Pair it again to bring it back. Disabling a disabled device changes nothing.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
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
    "/api/backoffice/devices/{deviceId}/pair": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Get a pairing code for a device
         * @description Issues a new 8-character code, shown only in this response, that works for 15 minutes; any earlier code stops working and the device waits to pair. Pairing a disabled device brings it back, when the plan has room.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    deviceId: string;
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
                        "application/json": components["schemas"]["PairingCodeResponse"];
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
    "/api/backoffice/payments": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * This restaurant's payment settings
         * @description The platform payment account for the restaurant's market and the settings of the stores you work in, with whether you can change them. A store nobody has saved settings for shows the defaults.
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
                        "application/json": components["schemas"]["PaymentSettingsResponse"];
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
    "/api/backoffice/payments/stores/{storeId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Change a store's payment settings
         * @description Needs payments.settings.write and If-Match with the store's ETag; a store nobody has saved settings for has its own ETag from the list. The storefront always takes cards. A surcharge applies on Sundays, on the listed dates or both, by the store's own calendar. Read-only in a shared demo restaurant.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["UpdateStorePaymentSettingsRequest"];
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
                        "application/json": components["schemas"]["StorePaymentSettingsResponse"];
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
    "/api/backoffice/menu": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The restaurant's menu
         * @description Every category, item and modifier group that isn't archived, each with the ETag to send when changing it, and what you can change.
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
                        "application/json": components["schemas"]["MenuResponse"];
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
    "/api/backoffice/menu/category-order": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Put the categories in order
         * @description Send every category once, in the new order; anything else answers 409. Needs If-Match with the menu's categoryOrderEtag. Categories that move get new ETags, so read the menu again before changing one.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path?: never;
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["CategoryOrderRequest"];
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
    "/api/backoffice/menu/preset-dishes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Dishes to add to the menu
         * @description About 40 ready-made dishes with a suggested price, and whether each is on the menu.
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
                        "application/json": components["schemas"]["PresetDishResponse"][];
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
    "/api/backoffice/menu/images": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Upload a photo
         * @description The body is a JPEG, PNG or WebP file of up to 5 MB and 25 megapixels. It is kept as WebP in two sizes, without its metadata. Save an item with its id to show it; a photo no item shows is deleted after 7 days. Refused in a shared demo restaurant.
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
                    "application/octet-stream": components["schemas"]["Stream"];
                };
            };
            responses: {
                /** @description Created */
                201: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["MenuImageResponse"];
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
    "/api/backoffice/menu/categories": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Add a category
         * @description Adds an empty category at the end of the menu. Refused in a shared demo restaurant, and when the menu has 10 categories.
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
                    "application/json": components["schemas"]["CategoryRequest"];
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
                        "application/json": components["schemas"]["CategoryResponse"];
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
    "/api/backoffice/menu/categories/{categoryId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Rename a category
         * @description Needs If-Match with the category's ETag. Refused in a shared demo restaurant.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    categoryId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["CategoryRequest"];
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
                        "application/json": components["schemas"]["CategoryResponse"];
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
        /**
         * Archive a category
         * @description Takes the category off the menu; its items stay, in their other categories or in none. Needs If-Match with the category's ETag. Refused in a shared demo restaurant.
         */
        delete: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    categoryId: string;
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
    "/api/backoffice/menu/categories/{categoryId}/item-order": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Put a category's items in order
         * @description Send every item in the category once, in the new order; anything else answers 409. Needs If-Match with the category's itemOrderEtag.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    categoryId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["ItemOrderRequest"];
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
    "/api/backoffice/menu/items": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Add an item
         * @description Adds an item or a combo at the end of each category you name. A combo's groups can have options that stand for items. Refused in a shared demo restaurant, and when the menu has 50 items.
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
                    "application/json": components["schemas"]["MenuItemRequest"];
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
                        "application/json": components["schemas"]["MenuItemResponse"];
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
    "/api/backoffice/menu/items/from-preset": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Add a preset dish
         * @description Adds one of the preset dishes as it is, at the end of each category you name; the only way to add an item in a shared demo restaurant. Answers 409 when the menu already has the dish, or has 50 items.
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
                    "application/json": components["schemas"]["PresetItemRequest"];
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
                        "application/json": components["schemas"]["MenuItemResponse"];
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
    "/api/backoffice/menu/items/{menuItemId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Change an item
         * @description Replaces the item, its categories and its modifier groups. It keeps its place in the categories it stays in. Needs If-Match with the item's ETag. A shared demo restaurant's items keep their name and description.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    menuItemId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["MenuItemRequest"];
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
                        "application/json": components["schemas"]["MenuItemResponse"];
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
        /**
         * Archive an item
         * @description Takes the item off the menu at every store. Needs If-Match with the item's ETag.
         */
        delete: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    menuItemId: string;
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
    "/api/backoffice/menu/modifier-groups": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Add a modifier group
         * @description Adds a group with its options, to offer on items. Refused in a shared demo restaurant, and when the menu has 30 groups.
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
                    "application/json": components["schemas"]["ModifierGroupRequest"];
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
                        "application/json": components["schemas"]["ModifierGroupResponse"];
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
    "/api/backoffice/menu/modifier-groups/{modifierGroupId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Change a modifier group and its options
         * @description Send every option in order: one with an id is changed, one without is added, and one left out is archived. Needs If-Match with the group's ETag. A shared demo restaurant's groups keep their names and options; prices, order and limits can change.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    modifierGroupId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["ModifierGroupRequest"];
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
                        "application/json": components["schemas"]["ModifierGroupResponse"];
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
        /**
         * Archive a modifier group
         * @description Takes the group and its options off every item. Needs If-Match with the group's ETag. Refused in a shared demo restaurant.
         */
        delete: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    modifierGroupId: string;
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
    "/api/backoffice/stores/{storeId}/menu": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The menu at one store
         * @description Every item and modifier option with its shared price, what the store changes about it, and whether it is sold out there.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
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
                        "application/json": components["schemas"]["StoreMenuResponse"];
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
    "/api/backoffice/stores/{storeId}/menu/items/{menuItemId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Set a store's price, hiding and place for an item
         * @description Needs If-Match with the item's ETag from the store's menu; one nobody has saved has its own ETag there. An empty price or place goes back to the shared menu's.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                    menuItemId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["StoreMenuItemRequest"];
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
                        "application/json": components["schemas"]["StoreMenuItemResponse"];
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
    "/api/backoffice/stores/{storeId}/menu/options/{modifierOptionId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Set a store's price and hiding for a modifier option
         * @description Needs If-Match with the option's ETag from the store's menu; one nobody has saved has its own ETag there. An empty price goes back to the shared menu's.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                    modifierOptionId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["StoreModifierOptionRequest"];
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
                        "application/json": components["schemas"]["StoreModifierOptionResponse"];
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
    "/api/backoffice/stores/{storeId}/menu/items/{menuItemId}/sold-out": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Mark an item sold out at a store
         * @description Until a time, or until someone marks it back in stock. Marking it again changes the time. It leaves the store's price for it alone.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
                    menuItemId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["SoldOutRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["SoldOutResponse"];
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
        post?: never;
        /**
         * Mark an item back in stock at a store
         * @description Does nothing when it is in stock already.
         */
        delete: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
                    menuItemId: string;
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/backoffice/stores/{storeId}/menu/options/{modifierOptionId}/sold-out": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Mark a modifier option sold out at a store
         * @description Until a time, or until someone marks it back in stock. Marking it again changes the time. It leaves the store's price for it alone.
         */
        put: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
                    modifierOptionId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["SoldOutRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["SoldOutResponse"];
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
        post?: never;
        /**
         * Mark a modifier option back in stock at a store
         * @description Does nothing when it is in stock already.
         */
        delete: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
                    modifierOptionId: string;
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/backoffice/stores/{storeId}/hours": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * A store's opening hours and closeout hour
         * @description Weekly hours in the store's own time, whether they have it open now, and a closeout hour that is waiting for its first day.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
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
                        "application/json": components["schemas"]["StoreHoursResponse"];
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
         * Change a store's opening hours and closeout hour
         * @description Replaces the whole week. Needs If-Match with the ETag read. A new closeout hour applies from the next trading day; past sales keep theirs.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["StoreHoursRequest"];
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
                        "application/json": components["schemas"]["StoreHoursResponse"];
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
    "/api/backoffice/stores/{storeId}/tables": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * A store's tables and their links
         * @description Each table with the link for its QR code, which opens the store's menu for an order at that table.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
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
                        "application/json": components["schemas"]["StoreTablesResponse"];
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
         * Add a table
         * @description Needs stores.tables.write. Read-only in a shared demo restaurant, like every change here.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["StoreTableRequest"];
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
                        "application/json": components["schemas"]["StoreTableResponse"];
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
    "/api/backoffice/stores/{storeId}/tables/{tableId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Rename a table
         * @description Needs stores.tables.write and If-Match with the table's ETag. Its link stays the same.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                    tableId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["StoreTableRequest"];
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
                        "application/json": components["schemas"]["StoreTableResponse"];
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
        /**
         * Archive a table
         * @description Needs stores.tables.write and If-Match with the table's ETag. Its link stops working at once and its name is free again. Past orders keep the name.
         */
        delete: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                    tableId: string;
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
    "/api/backoffice/stores/{storeId}/tables/{tableId}/replace-code": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Replace a table's code
         * @description Needs stores.tables.write and If-Match with the table's ETag. Gives the table a new link; the earlier ones stop working at once.
         */
        post: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                    tableId: string;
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
                        "application/json": components["schemas"]["StoreTableResponse"];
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
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/backoffice/promo-codes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The restaurant's promo codes
         * @description Each code with what it takes off, its limits, and how many orders used it. An order that is cancelled or expires doesn't count.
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
                        "application/json": components["schemas"]["PromoCodesResponse"];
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
         * Add a promo code
         * @description Takes a percent or an amount off the items of a whole order. Refused when the restaurant has 20 codes.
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
                    "application/json": components["schemas"]["PromoCodeRequest"];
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
                        "application/json": components["schemas"]["PromoCodeResponse"];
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
    "/api/backoffice/promo-codes/{promoCodeId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Change a promo code
         * @description Send everything it asks for: what is left out no longer applies. Needs If-Match with the code's ETag. Placed orders keep their discount.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    promoCodeId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["PromoCodeRequest"];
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
                        "application/json": components["schemas"]["PromoCodeResponse"];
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
         * Archive a promo code
         * @description It stops working at once and can be made again. Needs If-Match with the code's ETag. Placed orders keep their discount.
         */
        delete: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    promoCodeId: string;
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
    "/api/backoffice/stores/{storeId}/ordering": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * A store's ordering settings
         * @description Which orders the store takes from the storefront, the POS and kiosks, how long one takes to make, and its pickup slots.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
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
                        "application/json": components["schemas"]["StoreOrderingResponse"];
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
         * Change a store's ordering settings
         * @description Replaces all of them. Needs If-Match with the ETag read. Orders already placed aren't affected.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["StoreOrderingRequest"];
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
                        "application/json": components["schemas"]["StoreOrderingResponse"];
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
    "/api/backoffice/stores/{storeId}/taxes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * A store's taxes
         * @description What it charges today, the changes waiting for their date, and the presets for its market. A store without taxes charges none.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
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
                        "application/json": components["schemas"]["StoreTaxesResponse"];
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
    "/api/backoffice/stores/{storeId}/taxes/preset": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Put a store on a tax preset from today
         * @description Needs settings.write and If-Match with the ETag read. Scheduled changes go and taxes the preset doesn't have end; past dates keep their rates.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["ApplyTaxPresetRequest"];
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
                        "application/json": components["schemas"]["StoreTaxesResponse"];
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
    "/api/backoffice/stores/{storeId}/taxes/rates": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Change a tax from a date on
         * @description Needs settings.write and If-Match with the ETag read. Sets the rate and what it taxes from today or a later date; the same date again replaces that change.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["SetTaxRateRequest"];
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
                        "application/json": components["schemas"]["StoreTaxesResponse"];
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
    "/api/backoffice/stores/{storeId}/taxes/receipt": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        /**
         * Change what a store's receipts say
         * @description Needs settings.write and If-Match with the ETag read. Sets the title and the tax number. Orders placed before keep the text they were sold with.
         */
        put: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["SetReceiptRequest"];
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
                        "application/json": components["schemas"]["StoreTaxesResponse"];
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
    "/api/backoffice/stores/{storeId}/taxes/rates/{taxComponentId}": {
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
         * Cancel a scheduled tax change
         * @description Needs settings.write and If-Match with the ETag read. Only a change that hasn't started can be cancelled.
         */
        delete: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                    taxComponentId: string;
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
                        "application/json": components["schemas"]["StoreTaxesResponse"];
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
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/backoffice/stores/{storeId}/orders": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * A store's orders
         * @description Newest first, 50 a page by default, unpaid and expired ones included. Filter by status, type and trading day, or search by number or customer.
         */
        get: {
            parameters: {
                query?: {
                    /** @description An order number such as 12 or #12, or part of the customer's name, email address or, from four digits, phone number. Up to 80 characters. */
                    search?: string;
                    /** @description Only orders with one of these statuses, separated by commas, such as paid,preparing. */
                    status?: string;
                    /** @description Only orders of these types, separated by commas, such as pickup,delivery. */
                    type?: string;
                    /** @description The first trading day. */
                    from?: string;
                    /** @description The last trading day, itself included. */
                    to?: string;
                    /** @description Pass true for only the orders with a refund that failed, where the customer still has to get the money. */
                    refundFailed?: boolean;
                    /** @description The nextCursor of the page before, for the page after it. */
                    cursor?: string;
                    /** @description Orders a page, 1 to 200; 50 when left out. */
                    limit?: number;
                };
                header?: never;
                path: {
                    storeId: string;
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
                        "application/json": components["schemas"]["OrderPageResponse"];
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
    "/api/backoffice/stores/{storeId}/orders/kitchen": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The orders a store has work on
         * @description Paid and not with the customer yet, the first paid first. An order nobody has paid for is never here.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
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
                        "application/json": components["schemas"]["KitchenResponse"];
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
    "/api/backoffice/stores/{storeId}/orders/unpaid": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The orders that wait for their payment
         * @description Newest first, the first 50. For the board, which reads them by itself; the list above has the rest.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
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
                        "application/json": components["schemas"]["OrderPageResponse"];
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
    "/api/backoffice/stores/{storeId}/orders/{orderId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * One order
         * @description What was sold, its payments and every status it had.
         */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
                    orderId: string;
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
                        "application/json": components["schemas"]["OrderResponse"];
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
    "/api/backoffice/stores/{storeId}/orders/{orderId}/status": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Move an order along
         * @description Send the status it should have and the one it had when you looked. A status it has already answers 200. A 409 order.moved (someone was first), order.step_refused (that status can't follow) or order.payment_started has where the order is now in order. Only an unpaid order can be cancelled here.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    storeId: string;
                    orderId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["OrderStatusRequest"];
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
                        "application/json": components["schemas"]["OrderResponse"];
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
    "/api/backoffice/stores/{storeId}/orders/{orderId}/discounts": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Take something off an unpaid order
         * @description Send a percent or an amount, and a reason for the audit log. It comes off the items as they are now, then the tax is worked out again and the customer pays the new total. Needs If-Match with the order's ETag. A 409 order.moved (it no longer waits for its payment) or order.payment_started has where the order is now in order; checkout.total_too_small means too little would be left to pay by card.
         */
        post: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                    orderId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["OrderDiscountRequest"];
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
                        "application/json": components["schemas"]["OrderResponse"];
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
    "/api/backoffice/stores/{storeId}/orders/{orderId}/refunds/preview": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * See what a refund would give back
         * @description Send what you would send to refunds. The answer is what goes back for each line, with its tax, and nothing is changed. It refuses what the refund itself would: 409 order.not_refundable or order.step_refused, and 412 when the order changed.
         */
        post: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                };
                path: {
                    storeId: string;
                    orderId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["OrderRefundRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["OrderRefundPreviewResponse"];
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
    "/api/backoffice/stores/{storeId}/orders/{orderId}/refunds": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Give money back
         * @description All that is left, some lines or an amount, and the tip apart, with a reason for the audit log. A full refund can cancel an order nobody has started on, also when all of its money went back before. Needs If-Match with the order's ETag. The new refund is the last in refunds: pending until the payment provider confirms it, failed when it refused, and then nothing went back. A 409 order.not_refundable (nothing was paid, nothing is left, or a provider that isn't in use has the money) or order.step_refused (too late to cancel) has where the order is now in order. Never open to platform support.
         */
        post: {
            parameters: {
                query?: never;
                header: {
                    /** @description The ETag of the version being changed, as last read. `*` isn't accepted. */
                    "If-Match": string;
                    /** @description A new UUID for each attempt the person makes; the same one when the app retries that attempt. */
                    "Idempotency-Key": string;
                };
                path: {
                    storeId: string;
                    orderId: string;
                };
                cookie?: never;
            };
            requestBody: {
                content: {
                    "application/json": components["schemas"]["OrderRefundRequest"];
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
                        "application/json": components["schemas"]["OrderResponse"];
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
    "/api/backoffice/reports/dashboard": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The sales of a period
         * @description The figures, their trend, and the sales by source, order type, store, hour and tax. With compare=true also the figures of the days before: today against the same weekday last week up to this hour, yesterday and the last 7 days against a week earlier, months against the month before, 12 months against the 12 before. They are null while the summaries don't have those days yet. A custom period can't be compared and answers 400. Answers can be 30 seconds old.
         */
        get: {
            parameters: {
                query?: {
                    /** @description true for the figures of the days before too. */
                    compare?: boolean;
                    /** @description today, yesterday, last7Days, thisMonth, lastMonth, last12Months or custom, on each store's own trading days. today when left out. */
                    period?: string;
                    /** @description The first trading day of a custom period. */
                    from?: string;
                    /** @description The last trading day of a custom period, itself included. Up to 366 days. */
                    to?: string;
                    /** @description The ids of the stores, separated by commas. All of your stores when left out. */
                    stores?: string;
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
                        "application/json": components["schemas"]["DashboardResponse"];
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
    "/api/backoffice/reports/top-products": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * What sold the most in a period
         * @description By net sales or by quantity, 10 for each currency by default. A combo counts as the items in it, or as one product with combos=whole. Answers can be 30 seconds old.
         */
        get: {
            parameters: {
                query?: {
                    /** @description netSales or quantity. netSales when left out. */
                    by?: string;
                    /** @description parts to count a combo as the items in it, whole to count it as one product. parts when left out. */
                    combos?: string;
                    /** @description Products for each currency, 1 to 100; 10 when left out. */
                    limit?: number;
                    /** @description today, yesterday, last7Days, thisMonth, lastMonth, last12Months or custom, on each store's own trading days. today when left out. */
                    period?: string;
                    /** @description The first trading day of a custom period. */
                    from?: string;
                    /** @description The last trading day of a custom period, itself included. Up to 366 days. */
                    to?: string;
                    /** @description The ids of the stores, separated by commas. All of your stores when left out. */
                    stores?: string;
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
                        "application/json": components["schemas"]["TopProductsResponse"];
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
    "/api/backoffice/reports/sales-by-day": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The sales of each trading day
         * @description Every day of the period so far, with the same figures as the dashboard and their total. Answers can be 30 seconds old.
         */
        get: {
            parameters: {
                query?: {
                    /** @description today, yesterday, last7Days, thisMonth, lastMonth, last12Months or custom, on each store's own trading days. today when left out. */
                    period?: string;
                    /** @description The first trading day of a custom period. */
                    from?: string;
                    /** @description The last trading day of a custom period, itself included. Up to 366 days. */
                    to?: string;
                    /** @description The ids of the stores, separated by commas. All of your stores when left out. */
                    stores?: string;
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
                        "application/json": components["schemas"]["DayReportResponse"];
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
    "/api/backoffice/reports/products": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The sales of each product
         * @description Every item with sales or refunds in the period, the most net sales first, with their total. A combo counts as the items in it, or as one product with combos=whole; the total net sales are the same. Answers can be 30 seconds old.
         */
        get: {
            parameters: {
                query?: {
                    /** @description parts to count a combo as the items in it, whole to count it as one product. parts when left out. */
                    combos?: string;
                    /** @description today, yesterday, last7Days, thisMonth, lastMonth, last12Months or custom, on each store's own trading days. today when left out. */
                    period?: string;
                    /** @description The first trading day of a custom period. */
                    from?: string;
                    /** @description The last trading day of a custom period, itself included. Up to 366 days. */
                    to?: string;
                    /** @description The ids of the stores, separated by commas. All of your stores when left out. */
                    stores?: string;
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
                        "application/json": components["schemas"]["ProductReportResponse"];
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
    "/api/backoffice/reports/taxes": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The taxes of a period
         * @description What was collected of each tax at each rate, what of it went back and what is left. A refund counts on the day it was given back. Answers can be 30 seconds old.
         */
        get: {
            parameters: {
                query?: {
                    /** @description today, yesterday, last7Days, thisMonth, lastMonth, last12Months or custom, on each store's own trading days. today when left out. */
                    period?: string;
                    /** @description The first trading day of a custom period. */
                    from?: string;
                    /** @description The last trading day of a custom period, itself included. Up to 366 days. */
                    to?: string;
                    /** @description The ids of the stores, separated by commas. All of your stores when left out. */
                    stores?: string;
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
                        "application/json": components["schemas"]["TaxReportResponse"];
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
    "/api/backoffice/reports/refunds": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * Refunds by reason and discounts
         * @description What was given back for each reason, and what each promo code and the staff took off. Notes and what staff wrote aren't in it. Answers can be 30 seconds old. In the restaurant with a million orders all visitors share a few a minute, 429 after that.
         */
        get: {
            parameters: {
                query?: {
                    /** @description today, yesterday, last7Days, thisMonth, lastMonth, last12Months or custom, on each store's own trading days. today when left out. */
                    period?: string;
                    /** @description The first trading day of a custom period. */
                    from?: string;
                    /** @description The last trading day of a custom period, itself included. Up to 366 days. */
                    to?: string;
                    /** @description The ids of the stores, separated by commas. All of your stores when left out. */
                    stores?: string;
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
                        "application/json": components["schemas"]["RefundReportResponse"];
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
        put?: never;
        post?: never;
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/backoffice/performance": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** The database the comparisons run on */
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
                        "application/json": components["schemas"]["ComparedDatabaseResponse"];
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
    "/api/backoffice/performance/comparison": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * The last comparison of a report
         * @description Ask again until state isn't running. Server-Timing has the median time of each way.
         */
        get: {
            parameters: {
                query?: {
                    /** @description days, products or taxes. days when left out. */
                    report?: string;
                    /** @description 1 or 3; 1 when left out. */
                    years?: number;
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
                        "application/json": components["schemas"]["ComparisonResponse"];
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
        /**
         * Compare a report read in three ways
         * @description Runs in the background: 202, then read it with GET. One that ended less than half an hour ago, or took too long then, is given again with 200. One runs at a time, 409 while it is another, and a visitor starts one in 10 seconds, 429 before that.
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
                    "application/json": components["schemas"]["StartComparisonRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["ComparisonResponse"];
                    };
                };
                /** @description Accepted */
                202: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["ComparisonResponse"];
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
    "/api/backoffice/customers/search": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Find customers
         * @description Everyone who ordered from the restaurant, in any store, those who ordered last first. Changes nothing; it is a POST so that what is searched for is in no address.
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
                    "application/json": components["schemas"]["CustomerSearchRequest"];
                };
            };
            responses: {
                /** @description OK */
                200: {
                    headers: {
                        [name: string]: unknown;
                    };
                    content: {
                        "application/json": components["schemas"]["CustomerPageResponse"];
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
        delete?: never;
        options?: never;
        head?: never;
        patch?: never;
        trace?: never;
    };
    "/api/backoffice/customers/{customerId}": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /** One customer */
        get: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    customerId: string;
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
                        "application/json": components["schemas"]["CustomerResponse"];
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
    "/api/backoffice/customers/{customerId}/orders": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        /**
         * A customer's orders
         * @description Those in the stores you work in, the latest first, also the ones that weren't paid. So there can be fewer or more than orderCount says.
         */
        get: {
            parameters: {
                query?: {
                    /** @description The nextCursor of the page before, for the page after it. */
                    cursor?: string;
                    /** @description Orders a page, 1 to 200; 50 when left out. */
                    limit?: number;
                };
                header?: never;
                path: {
                    customerId: string;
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
                        "application/json": components["schemas"]["CustomerOrderPageResponse"];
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
    "/api/backoffice/customers/{customerId}/erase": {
        parameters: {
            query?: never;
            header?: never;
            path?: never;
            cookie?: never;
        };
        get?: never;
        put?: never;
        /**
         * Erase a customer's details
         * @description Empties the name, email address, phone number, addresses, instructions, tracking links, refund notes, the reasons for discounts and kept order emails of the customer and of all their orders, in every store. It can't be undone. Amounts, items, taxes and payments stay. A 409 customer.order_under_way means one of their orders isn't finished. A 403 auth.step_up_required means the last sign-in is over 5 minutes ago: sign in again. Erasing them again changes nothing. Refused in a shared demo restaurant.
         */
        post: {
            parameters: {
                query?: never;
                header?: never;
                path: {
                    customerId: string;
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
        /**
         * @description Who acted, as the audit log records it (D1.2l, D8.2 (3)).
         * @enum {unknown}
         */
        ActorType: "staffMember" | "platformStaff" | "customer" | "device" | "system" | "anonymous";
        /** @description A new POS terminal or kiosk. */
        AddDeviceRequest: {
            /**
             * Format: uuid
             * @description One of the stores you work in.
             */
            storeId: string;
            /** @description POS or kiosk; it can't change later. */
            type: components["schemas"]["DeviceType"];
            /** @description What staff call it, such as Front counter; up to 100 characters. Required; null gets the name's own message. */
            name: null | string;
        };
        /** @description A new passkey, as navigator.credentials.create returned it. */
        AddPasskeyRequest: {
            /** @description The PublicKeyCredential, serialised with toJSON(). */
            credential: components["schemas"]["JsonElement"];
            /** @description A name to tell it apart, such as "Work laptop"; "Passkey" when left out. */
            name?: null | string;
        };
        /** @description The preset to put a store on. */
        ApplyTaxPresetRequest: {
            /** @description The preset's key. Required. */
            preset?: null | string;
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
        /** @description A new authenticator secret, inactive until a code from it is confirmed. */
        AuthenticatorSetupResponse: {
            /** @description The secret to type into the app, in lowercase groups of 4. */
            sharedKey: string;
            /** @description The same secret as an otpauth:// link, for a QR code. */
            authenticatorUri: string;
        };
        /** @description The categories in their new order. */
        CategoryOrderRequest: {
            /** @description Every category once. Required. */
            categoryIds?: null | string[];
        };
        /** @description A category's name. */
        CategoryRequest: {
            /** @description What customers see, such as Burgers; up to 60 characters. Required. */
            name?: null | string;
        };
        /** @description A section of the menu. */
        CategoryResponse: {
            /**
             * Format: uuid
             * @description The category's id.
             */
            id: string;
            /** @description Its name. */
            name: string;
            /** @description The items in it, in order. */
            itemIds: string[];
            /** @description The version to send in If-Match when renaming or archiving it. */
            etag: string;
            /** @description The version of its items' order, to send in If-Match when changing that order. */
            itemOrderEtag: string;
        };
        /** @description A closeout hour that is saved but doesn't apply yet. */
        CloseoutChangeResponse: {
            /**
             * Format: int32
             * @description The hour that ends today's trading day.
             */
            currentHour: number;
            /**
             * Format: date
             * @description The first trading day that ends at the new hour.
             */
            appliesOn: string;
        };
        /** @description What the figures are measured on. */
        ComparedDatabaseResponse: {
            /** @description The database server, such as SQL Server 2025. */
            server: string;
            /** @description Its edition. */
            edition: string;
            /**
             * Format: int64
             * @description The orders in the database.
             */
            orders: number;
            /**
             * Format: date-time
             * @description When the summaries were last brought up to date.
             */
            summariesBuiltAt: unknown;
        };
        /** @description A comparison: where it is, and the last result. */
        ComparisonResponse: {
            /** @description none until someone has run it. */
            state: components["schemas"]["ComparisonState"];
            /**
             * Format: int32
             * @description The steps done of a running one.
             */
            step: number;
            /**
             * Format: int32
             * @description The steps it has.
             */
            steps: number;
            /** @description What the ways took that are done, while the others still run. */
            measured: components["schemas"]["WayResponse"][];
            result: null | components["schemas"]["ComparisonResultResponse"];
            /**
             * Format: date-time
             * @description Until when starting it gives this again and runs nothing.
             */
            keptUntil: unknown;
        };
        /** @description One report read in three ways. */
        ComparisonResultResponse: {
            /**
             * Format: date
             * @description The first trading day.
             */
            from: string;
            /**
             * Format: date
             * @description The last trading day.
             */
            to: string;
            /**
             * Format: date-time
             * @description When it was measured.
             */
            measuredAt: unknown;
            /** @description From the orders without the columnstore indexes, from the orders with them, and from the summaries. */
            ways: components["schemas"]["WayResponse"][];
            /** @description What it was measured on. */
            database: components["schemas"]["ComparedDatabaseResponse"];
        };
        /**
         * @description Where a comparison is.
         * @enum {unknown}
         */
        ComparisonState: "none" | "running" | "done" | "timedOut" | "failed";
        /** @description A code from the authenticator app being set up. */
        ConfirmAuthenticatorRequest: {
            /** @description The 6-digit code the app shows now. */
            code: string;
        };
        ConfirmPasswordResetRequest: {
            token: string;
            newPassword: string;
        };
        /** @description The days in one currency. */
        CurrencyDaysResponse: {
            /** @description Its ISO 4217 code. */
            currency: string;
            /** @description All of the period. */
            total: components["schemas"]["SalesFiguresResponse"];
            /** @description Every day so far, also those without sales. */
            days: components["schemas"]["DaySalesResponse"][];
        };
        /** @description The items in one currency. */
        CurrencyProductsResponse: {
            /** @description Its ISO 4217 code. */
            currency: string;
            /** @description All items together. */
            total: components["schemas"]["ProductAmountsResponse"];
            /** @description Each item, the most net sales first. */
            products: components["schemas"]["ProductRowResponse"][];
        };
        /** @description The refunds and discounts in one currency. */
        CurrencyRefundsResponse: {
            /** @description Its ISO 4217 code. */
            currency: string;
            /** @description Everything given back, with tax and tips. */
            refunded: components["schemas"]["Money"];
            /** @description For each reason, the most first. */
            refunds: components["schemas"]["RefundReasonResponse"][];
            /** @description Everything taken off, without tax. */
            discounted: components["schemas"]["Money"];
            /** @description Each promo code, the most first, and then what staff gave. */
            discounts: components["schemas"]["DiscountRowResponse"][];
        };
        /** @description The sales in one currency. */
        CurrencySalesResponse: {
            /** @description Its ISO 4217 code. */
            currency: string;
            /** @description All of the period. */
            figures: components["schemas"]["SalesFiguresResponse"];
            before: null | components["schemas"]["SalesFiguresResponse"];
            /** @description Every step of the period so far, also those without sales. */
            trend: components["schemas"]["TrendPointResponse"][];
            /** @description For each source that sold something. */
            bySource: components["schemas"]["SourceSalesResponse"][];
            /** @description For each order type that was sold. */
            byType: components["schemas"]["TypeSalesResponse"][];
            /** @description For each store, also those without sales. */
            byStore: components["schemas"]["StoreSalesResponse"][];
            /** @description For each hour of a weekday with sales; an hour that isn't here had none. */
            byHour: components["schemas"]["HourSalesResponse"][];
            /** @description For each tax at each rate. */
            taxes: components["schemas"]["TaxSalesResponse"][];
        };
        /** @description The taxes in one currency. */
        CurrencyTaxesResponse: {
            /** @description Its ISO 4217 code. */
            currency: string;
            /** @description All taxes on what was sold. */
            collected: components["schemas"]["Money"];
            /** @description What of them was given back. */
            refunded: components["schemas"]["Money"];
            /** @description What is left. */
            left: components["schemas"]["Money"];
            /** @description Each tax at each rate. Several can be on the same sale, so what they are on isn't added up. */
            taxes: components["schemas"]["TaxRowResponse"][];
        };
        /** @description What keeping customer details for so many days would empty. */
        CustomerDetailsPreviewResponse: {
            /**
             * Format: int32
             * @description The finished orders that are older already.
             */
            orders: number;
            /**
             * Format: date-time
             * @description They were placed before this.
             */
            placedBefore: unknown;
            /**
             * Format: date-time
             * @description When the next order's details go; null when there is no newer order.
             */
            nextAt: unknown;
        };
        /** @description How long to keep customers' details on orders. */
        CustomerDetailsSettingsRequest: {
            /**
             * Format: int32
             * @description How many days after an order was placed its customer's details are emptied, from 30 to 3650; null keeps them.
             */
            keepDays: null | number;
        };
        /** @description How long the restaurant keeps its customers' details on orders. */
        CustomerDetailsSettingsResponse: {
            /**
             * Format: int32
             * @description How many days after an order was placed its customer's details are emptied; null keeps them.
             */
            keepDays: null | number;
            /** @description Whether you can change it. */
            canChange: boolean;
            /** @description Why you can't, to show beside it; null when you can. */
            readOnlyReason: null | string;
            /** @description The version to send in If-Match when changing it. */
            etag: string;
        };
        /** @description One page of a customer's orders, the latest first. */
        CustomerOrderPageResponse: {
            /** @description The orders in the stores you work in. */
            orders: components["schemas"]["CustomerOrderResponse"][];
            /** @description Pass as `cursor` for the next page; null on the last page. */
            nextCursor: null | string;
        };
        /** @description An order of a customer. */
        CustomerOrderResponse: {
            /**
             * Format: uuid
             * @description The order.
             */
            id: string;
            /**
             * Format: uuid
             * @description The store it is from.
             */
            storeId: string;
            /** @description The store's name. */
            storeName: string;
            /**
             * Format: int32
             * @description What people call it by; it starts again at 1 every trading day.
             */
            number: number;
            /**
             * Format: date
             * @description The trading day it counts towards.
             */
            businessDate: string;
            /**
             * Format: date-time
             * @description When it was placed.
             */
            placedAt: unknown;
            /** @description How the customer gets it. */
            type: components["schemas"]["OrderType"];
            /** @description Where it is. */
            status: components["schemas"]["OrderStatus"];
            /** @description What has been paid, or given back. */
            paymentStatus: components["schemas"]["PaymentStatus"];
            /** @description What the customer pays. */
            total: components["schemas"]["Money"];
        };
        /** @description One page of the restaurant's customers, those who ordered last first. */
        CustomerPageResponse: {
            /** @description The customers. */
            customers: components["schemas"]["CustomerResponse"][];
            /** @description Pass as `cursor` for the next page; null on the last page. */
            nextCursor: null | string;
        };
        /** @description Someone who ordered from the restaurant. */
        CustomerResponse: {
            /**
             * Format: uuid
             * @description The customer.
             */
            id: string;
            /** @description Their name on their latest order; null when it was erased. */
            name: null | string;
            /** @description Their email address; null when it was erased. */
            email: null | string;
            /** @description Their phone number; null when it was erased. */
            phone: null | string;
            /** @description Whether they agreed to marketing. */
            marketingConsent: boolean;
            /** @description Whether their details were erased. */
            isErased: boolean;
            /**
             * Format: int32
             * @description The orders they paid for, in all of the restaurant's stores.
             */
            orderCount: number;
            /**
             * Format: date-time
             * @description When they first ordered; null when they never paid.
             */
            firstOrderAt: unknown;
            /**
             * Format: date-time
             * @description When they last ordered; null when they never paid.
             */
            lastOrderAt: unknown;
            /** @description Why nobody can erase their details here, to show in place of the button; null when that is possible, and in a list. */
            eraseRefusal?: null | string;
        };
        /** @description Which customers to list. */
        CustomerSearchRequest: {
            /** @description A part of the name or the email address, or at least 4 digits of the phone number. Everyone when left out. */
            search?: null | string;
            /** @description The nextCursor of the page before, for the page after it. */
            cursor?: null | string;
            /**
             * Format: int32
             * @description Customers a page, 1 to 200; 50 when left out.
             */
            limit?: null | number;
        };
        /** @description What the dashboard shows for a period and stores. */
        DashboardResponse: {
            /**
             * Format: date
             * @description The first trading day.
             */
            from: string;
            /**
             * Format: date
             * @description The last trading day.
             */
            to: string;
            /**
             * Format: date-time
             * @description Up to when changes to orders are counted. Null when the older days aren't added up yet, which happens once, after an update.
             */
            changesUpTo: unknown;
            /** @description How long a step of the trend is. */
            trendStep: components["schemas"]["TrendStep"];
            /** @description The sales, apart for each currency; amounts in two currencies are never added up. The restaurant's own is always there. */
            currencies: components["schemas"]["CurrencySalesResponse"][];
        };
        /** @enum {unknown} */
        DayOfWeek: "sunday" | "monday" | "tuesday" | "wednesday" | "thursday" | "friday" | "saturday";
        /** @description The sales of each trading day. */
        DayReportResponse: {
            /**
             * Format: date
             * @description The first trading day.
             */
            from: string;
            /**
             * Format: date
             * @description The last trading day.
             */
            to: string;
            /**
             * Format: date-time
             * @description Up to when changes to orders are counted. Null when the older days aren't added up yet.
             */
            changesUpTo: unknown;
            /** @description The sales, apart for each currency. The restaurant's own is always there. */
            currencies: components["schemas"]["CurrencyDaysResponse"][];
        };
        /** @description The sales of one trading day. */
        DaySalesResponse: {
            /** Format: date */
            day: string;
            figures: components["schemas"]["SalesFiguresResponse"];
        };
        /** @description How many devices count against the plan. */
        DeviceAllowanceResponse: {
            /**
             * Format: int32
             * @description Devices that aren't disabled.
             */
            inUse: number;
            /**
             * Format: int32
             * @description How many the plan allows.
             */
            max: number;
        };
        /** @description The restaurant's devices, with the plan's allowance and whether you can change them. */
        DeviceListResponse: {
            /** @description The devices of the stores you work in, by store and name. */
            devices: components["schemas"]["DeviceResponse"][];
            /** @description How many devices count against the plan, across every store. */
            allowance: components["schemas"]["DeviceAllowanceResponse"];
            /** @description Whether you can add or change devices. */
            canChange: boolean;
            /** @description Why you can't, to show beside the list; null when you can. */
            readOnlyReason: null | string;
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
        /**
         * @description What an item suits or warns about.
         * @enum {unknown}
         */
        DietaryTag: "vegetarian" | "vegan" | "glutenFree" | "containsNuts" | "spicy";
        /** @description What one promo code took off, or staff did. */
        DiscountRowResponse: {
            /** @description A promo code, or staff. */
            kind: components["schemas"]["OrderDiscountKind"];
            /** @description The promo code. Null for what staff gave, whose reasons stand with the orders. */
            code: null | string;
            /**
             * Format: int32
             * @description How many times it was given.
             */
            count: number;
            /** @description What it took off, without tax. */
            amount: components["schemas"]["Money"];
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
        /** @description What was sold in one hour of a weekday. */
        HourSalesResponse: {
            /** @description The weekday of the trading day, so an hour after midnight can belong to the day before. */
            weekday: components["schemas"]["DayOfWeek"];
            /**
             * Format: int32
             * @description The hour on the store's clock, 0 to 23.
             */
            hour: number;
            /** @description Its net sales. */
            netSales: components["schemas"]["Money"];
            /**
             * Format: int32
             * @description Its paid orders.
             */
            orders: number;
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
        InviteRequest: {
            /** @description One plain address, with no display name or spaces. */
            email: string;
            /** @description The name the team sees, on one line. */
            displayName: string;
            /** Format: uuid */
            roleId: string;
            allStores?: boolean;
            storeIds: string[];
        };
        InviteResponse: {
            /** Format: uuid */
            inviteId: string;
            /** Format: uuid */
            membershipId: string;
            /** Format: date-time */
            expiresAt: unknown;
        };
        InviteTokenRequest: {
            token: string;
        };
        /** @description A modifier group on an item. */
        ItemModifierGroupRequest: {
            /**
             * Format: uuid
             * @description One of the menu's modifier groups.
             */
            modifierGroupId?: string;
            /**
             * Format: int32
             * @description The fewest options to choose on this item; null uses the group's.
             */
            minSelections?: null | number;
            /**
             * Format: int32
             * @description The most options to choose on this item; null uses the group's.
             */
            maxSelections?: null | number;
        };
        /** @description A modifier group on an item. */
        ItemModifierGroupResponse: {
            /**
             * Format: uuid
             * @description The group.
             */
            modifierGroupId: string;
            /**
             * Format: int32
             * @description The fewest options to choose on this item; null uses the group's.
             */
            minSelections: null | number;
            /**
             * Format: int32
             * @description The most options to choose on this item; null uses the group's.
             */
            maxSelections: null | number;
        };
        /** @description A category's items in their new order. */
        ItemOrderRequest: {
            /** @description Every item in the category once. Required. */
            itemIds?: null | string[];
        };
        JsonElement: unknown;
        /** @description Something to make. */
        KitchenLineResponse: {
            /**
             * Format: uuid
             * @description The line.
             */
            id: string;
            /** @description Whether it is an item, a combo or a part of one. */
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
            /**
             * Format: int32
             * @description How many of them the customer got the money back for.
             */
            givenBack: number;
            /** @description The choices made for it. */
            options: string[];
        };
        /** @description A paid order to make or hand over. */
        KitchenOrderResponse: {
            /**
             * Format: uuid
             * @description The order.
             */
            id: string;
            /**
             * Format: int32
             * @description What people call it by.
             */
            number: number;
            /** @description Where it comes from. */
            source: components["schemas"]["OrderSource"];
            /** @description How the customer gets it. */
            type: components["schemas"]["OrderType"];
            /** @description Where it is. */
            status: components["schemas"]["OrderStatus"];
            /**
             * Format: date-time
             * @description When it was placed.
             */
            placedAt: unknown;
            /**
             * Format: date-time
             * @description When it was paid, which is when the kitchen got it.
             */
            paidAt: unknown;
            /**
             * Format: date-time
             * @description When it got its status.
             */
            statusSince: unknown;
            /**
             * Format: date-time
             * @description When the customer wants to pick it up; null for as soon as possible.
             */
            pickupAt: unknown;
            /** @description Who ordered. */
            customerName: null | string;
            /** @description The table to bring it to. */
            tableNumber: null | string;
            /** @description What the customer wants the store to know. */
            instructions: null | string;
            /** @description What to make, without its charges. */
            lines: components["schemas"]["KitchenLineResponse"][];
            /** @description The statuses it can be given next. */
            nextStatuses: components["schemas"]["OrderStatus"][];
            /** @description Its version. */
            etag: string;
        };
        /** @description What a store still has work on. */
        KitchenResponse: {
            /**
             * Format: uuid
             * @description The store.
             */
            storeId: string;
            /** @description Its name. */
            storeName: string;
            /** @description Whether you can move its orders along. */
            canChange: boolean;
            /** @description Why you can't; null when you can. */
            readOnlyReason: null | string;
            /** @description The orders, the longest waiting first. */
            orders: components["schemas"]["KitchenOrderResponse"][];
            /** @description Whether there are more than these: only the ones that wait longest and the newest are here. */
            hasMore: boolean;
            /**
             * Format: int32
             * @description How many orders of the last 60 days have a refund that failed, where the customer still has to get the money.
             */
            failedRefunds: number;
        };
        /** @description An item on the store's menu with too little left to choose from. */
        LackingItemResponse: {
            /**
             * Format: uuid
             * @description The item.
             */
            menuItemId: string;
            /** @description The groups with too few options left, in the item's order. */
            modifierGroupNames: string[];
        };
        /**
         * @description The tax market a tenant trades in.
         * @enum {unknown}
         */
        Market: "us" | "au";
        /** @description The demo persona this session belongs to. */
        MeDemo: {
            /** @description The persona's key, such as `manager`. */
            persona: string;
            /** @description Every persona of this restaurant, this one included. */
            personas: components["schemas"]["MePersona"][];
        };
        /** @description An uploaded photo or a preset image, in two sizes. */
        MenuImageResponse: {
            /**
             * Format: uuid
             * @description An uploaded photo's id, to send when saving an item with it; null for a preset image.
             */
            id: null | string;
            /** @description A preset image's key, to send when saving an item with it; null for an uploaded photo. */
            presetKey: null | string;
            /** @description The one for lists: an uploaded photo at most 400 pixels wide and high. */
            small: components["schemas"]["ImageFileResponse"];
            /** @description The one to look at: an uploaded photo at most 1,600 pixels wide and high. */
            large: components["schemas"]["ImageFileResponse"];
        };
        /**
         * @description What a menu item is.
         * @enum {unknown}
         */
        MenuItemKind: "standard" | "combo";
        /** @description An item as it should be. Fields are nullable so an unknown item answers 404 first. */
        MenuItemRequest: {
            kind?: null | components["schemas"]["MenuItemKind"];
            /** @description What customers see; up to 100 characters. Required. */
            name?: null | string;
            /** @description What it is; up to 500 characters, or empty for none. */
            description?: null | string;
            basePrice?: null | components["schemas"]["Money"];
            /**
             * Format: uuid
             * @description One of the restaurant's tax categories. Required.
             */
            taxCategoryId?: null | string;
            /** @description What it suits or warns about; empty for nothing. Required. */
            dietaryTags?: null | components["schemas"]["DietaryTag"][];
            /** @description The categories it is in; empty for none. Required. */
            categoryIds?: null | string[];
            /** @description The modifier groups it offers, in order; empty for none. Required. */
            modifierGroups?: null | components["schemas"]["ItemModifierGroupRequest"][];
            /**
             * Format: uuid
             * @description The uploaded photo it shows; null for none.
             */
            imageId?: null | string;
            /** @description The preset image it shows instead of an uploaded photo; null for none. */
            presetImageKey?: null | string;
            /**
             * Format: uuid
             * @description The combo offered to who buys this item alone; null for none. One of its groups needs an option that stands for the item.
             */
            mealUpgradeComboId?: null | string;
        };
        /** @description Something the restaurant sells. */
        MenuItemResponse: {
            /**
             * Format: uuid
             * @description The item's id.
             */
            id: string;
            /** @description Whether it is a combo. It never changes. */
            kind: components["schemas"]["MenuItemKind"];
            /** @description Its name. */
            name: string;
            /** @description What it is; null for none. */
            description: null | string;
            /** @description The price before modifiers, at stores without their own. */
            basePrice: components["schemas"]["Money"];
            /**
             * Format: uuid
             * @description How it is taxed.
             */
            taxCategoryId: string;
            /** @description What it suits or warns about. */
            dietaryTags: components["schemas"]["DietaryTag"][];
            /** @description The categories it is in, in menu order. */
            categoryIds: string[];
            /** @description The choices it offers, in order. */
            modifierGroups: components["schemas"]["ItemModifierGroupResponse"][];
            image: null | components["schemas"]["MenuImageResponse"];
            /**
             * Format: uuid
             * @description The combo offered to who buys it alone; null for none. It is only offered while the item is one of its options.
             */
            mealUpgradeComboId: null | string;
            /** @description The version to send in If-Match when changing or archiving it. */
            etag: string;
        };
        /** @description How much a menu can hold. */
        MenuLimitsResponse: {
            /**
             * Format: int32
             * @description Categories.
             */
            categories: number;
            /**
             * Format: int32
             * @description Items.
             */
            items: number;
            /**
             * Format: int32
             * @description Modifier groups.
             */
            modifierGroups: number;
            /**
             * Format: int32
             * @description Options in one modifier group.
             */
            optionsPerGroup: number;
        };
        /** @description The restaurant's menu, and what you can change on it. */
        MenuResponse: {
            /** @description The currency of every price on it. */
            currency: string;
            /** @description Whether you can change it. */
            canChange: boolean;
            /** @description Why you can't, to show beside it; null when you can. */
            readOnlyReason: null | string;
            /** @description A shared demo restaurant: names and descriptions stay as they are, and categories and modifier groups can't be added or archived. */
            textLocked: boolean;
            /** @description Whether an item can show a photo of its own. Demo restaurants use the preset images only. */
            canUploadPhotos: boolean;
            /** @description The tax categories an item or option can have. */
            taxCategories: components["schemas"]["TaxCategoryResponse"][];
            /** @description The categories, in menu order. */
            categories: components["schemas"]["CategoryResponse"][];
            /** @description The version of that order, to send in If-Match when changing it. */
            categoryOrderEtag: string;
            /** @description Every item, by name. */
            items: components["schemas"]["MenuItemResponse"][];
            /** @description Every modifier group, by name. */
            modifierGroups: components["schemas"]["ModifierGroupResponse"][];
            /** @description The images any item can show without an upload. */
            presetImages: components["schemas"]["PresetImageResponse"][];
            /** @description How much the menu can hold. */
            limits: components["schemas"]["MenuLimitsResponse"];
        };
        /** @description A demo persona you can sign in as. */
        MePersona: {
            /** @description The key to sign in with. */
            key: string;
            /** @description The persona's role. */
            role: string;
        };
        /** @description What you may do in this restaurant. */
        MeResponse: {
            /**
             * Format: uuid
             * @description Your membership here; the audit log names you by it.
             */
            membershipId: string;
            /** @description Your name in this restaurant. */
            displayName: string;
            /** @description The restaurant's name. */
            restaurant: string;
            /** @description Your role. */
            role: components["schemas"]["MeRole"];
            /** @description Your effective permission keys, sorted. */
            permissions: string[];
            /** @description The stores you work in. */
            stores: components["schemas"]["MeStores"];
            /** @description The features this restaurant has, such as `devices`. */
            features: string[];
            /** @description Changes whenever your role, permissions or stores change. */
            version: string;
            demo: null | components["schemas"]["MeDemo"];
            support: null | components["schemas"]["MeSupport"];
        };
        /** @description Your role. */
        MeRole: {
            /**
             * Format: uuid
             * @description The role's id.
             */
            id: string;
            /** @description The role's name. */
            name: string;
        };
        /** @description A store you work in. */
        MeStore: {
            /**
             * Format: uuid
             * @description The store's id.
             */
            id: string;
            /** @description The store's name. */
            name: string;
        };
        /** @description The stores you work in. */
        MeStores: {
            /** @description Whether you work in every store, including ones added later. */
            allStores: boolean;
            /** @description Your stores, when you don't work in all of them. */
            storeIds: string[];
            /** @description Your stores by name, without archived ones. */
            open: components["schemas"]["MeStore"][];
        };
        /** @description The support session this is (D1.2k): platform staff in the restaurant's back office. */
        MeSupport: {
            /**
             * Format: uuid
             * @description The support session.
             */
            sessionId: string;
            /** @description The platform staff member. */
            adminName: string;
            /**
             * Format: date-time
             * @description When it ends however active it stays; it also ends after 15 minutes without use.
             */
            endsAt: unknown;
            /** @description Whether it can only look. */
            readOnly: boolean;
            /** @description The admin app's page for this session, where its admin allows changes or ends it. */
            adminUrl: string;
        };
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
        /** @description A modifier group as it should be, with every option. Fields are nullable so an unknown group answers 404 first. */
        ModifierGroupRequest: {
            /** @description What customers see, such as Choose a side; up to 60 characters. Required. */
            name?: null | string;
            /** @description What the kitchen sees; up to 60 characters, or empty to use the name. */
            kitchenName?: null | string;
            /**
             * Format: int32
             * @description The fewest options to choose; above 0 makes a choice required. Required.
             */
            minSelections?: null | number;
            /**
             * Format: int32
             * @description The most options to choose; null for any number.
             */
            maxSelections?: null | number;
            /**
             * Format: int32
             * @description How many choices are free before options add their price.
             */
            freeSelections?: number;
            /** @description Every option, in order; 1 to 30. Required. */
            options?: null | components["schemas"]["ModifierOptionRequest"][];
        };
        /** @description A choice customers make on an item. Items can share one. */
        ModifierGroupResponse: {
            /**
             * Format: uuid
             * @description The group's id.
             */
            id: string;
            /** @description What customers see. */
            name: string;
            /** @description What the kitchen sees; null uses the name. */
            kitchenName: null | string;
            /**
             * Format: int32
             * @description The fewest options to choose.
             */
            minSelections: number;
            /**
             * Format: int32
             * @description The most options to choose; null for any number.
             */
            maxSelections: null | number;
            /**
             * Format: int32
             * @description How many choices are free before options add their price.
             */
            freeSelections: number;
            /** @description The options, in order. */
            options: components["schemas"]["ModifierOptionResponse"][];
            /** @description The version to send in If-Match when changing the group or its options, or archiving it. */
            etag: string;
        };
        /** @description One option of a modifier group. */
        ModifierOptionRequest: {
            /**
             * Format: uuid
             * @description The option to change; null adds one.
             */
            id?: null | string;
            /** @description What customers see, such as Onion rings; up to 60 characters. Required. */
            name?: null | string;
            priceDelta?: null | components["schemas"]["Money"];
            /**
             * Format: uuid
             * @description Its own tax category; null uses the item's, and must be null for a part.
             */
            taxCategoryId?: null | string;
            /**
             * Format: uuid
             * @description The standard item it stands for in a combo; null for a plain choice. Only combos can offer such a group.
             */
            linkedMenuItemId?: null | string;
            /** @description Chosen until the customer changes it. */
            isDefault?: boolean;
        };
        /** @description One option of a modifier group. */
        ModifierOptionResponse: {
            /**
             * Format: uuid
             * @description The option's id.
             */
            id: string;
            /** @description Its name. */
            name: string;
            /** @description What it adds to the item's price. */
            priceDelta: components["schemas"]["Money"];
            /**
             * Format: uuid
             * @description Its own tax category; null uses the item's. Always null for a part, which is taxed as the item it stands for.
             */
            taxCategoryId: null | string;
            /**
             * Format: uuid
             * @description The item it stands for in a combo, which may be archived; null for a plain choice.
             */
            linkedMenuItemId: null | string;
            /** @description Chosen until the customer changes it. */
            isDefault: boolean;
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
        /** @description One audit log entry a support session caused. */
        NoticeChange: {
            /**
             * Format: date-time
             * @description When.
             */
            at: unknown;
            /** @description What, such as `device.renamed` or `support.write_refused`. */
            action: string;
            /** @description What it was done to. */
            entityType: null | string;
            /** @description Which one. */
            entityKey: null | string;
            /** @description Why, where the entry has one, such as the reason for allowing changes. */
            reason: null | string;
        };
        /** @description The restaurant's notices. */
        NoticeListResponse: {
            /** @description Newest first. */
            notices: components["schemas"]["NoticeResponse"][];
        };
        /** @description A support session that ended. */
        NoticeResponse: {
            /**
             * Format: uuid
             * @description The notice.
             */
            id: string;
            /** @description What it is about: `support_session_ended`. */
            kind: string;
            /** @description The platform staff member who ran the session. */
            adminName: string;
            /** @description Why they started it. */
            reason: string;
            /**
             * Format: date-time
             * @description When it started.
             */
            startedAt: unknown;
            /**
             * Format: date-time
             * @description When it ended.
             */
            endedAt: unknown;
            /** @description How: `manual`, `time_limit`, `idle` or `revoked`. */
            endedBy: string;
            /** @description Whether the session was allowed to make changes. */
            changesAllowed: boolean;
            /** @description Whether someone has dismissed it. */
            read: boolean;
            /** @description What the session did, from the audit log, newest first: up to 50, changes before refused attempts. */
            changes: components["schemas"]["NoticeChange"][];
            /** @description Whether it did more than Changes holds. */
            moreChanges: boolean;
        };
        /** @description Where a delivery goes. */
        OrderAddressResponse: {
            /** @description Street and number. */
            line1: null | string;
            /** @description Flat, floor or building. */
            line2: null | string;
            /** @description The city or suburb. */
            city: null | string;
            /** @description The state. */
            region: null | string;
            /** @description The postal code. */
            postalCode: null | string;
        };
        /** @description Who ordered. */
        OrderCustomerResponse: {
            /** @description Their name. */
            name: null | string;
            /** @description Their email address. */
            email: null | string;
            /** @description Their phone number. */
            phone: null | string;
        };
        /**
         * @description Where a discount comes from (D1.10).
         * @enum {unknown}
         */
        OrderDiscountKind: "promoCode" | "comp";
        /** @description Something to take off an unpaid order. */
        OrderDiscountRequest: {
            /**
             * Format: int32
             * @description The percent off what the items come to now, from 1 to 100. Send this or an amount.
             */
            percent?: null | number;
            amountOff?: null | components["schemas"]["Money"];
            /** @description Why, in up to 160 characters. Required. It goes in the audit log. */
            reason?: null | string;
        };
        /** @description A discount on an order. */
        OrderDiscountResponse: {
            /** @description Where it comes from. */
            kind: components["schemas"]["OrderDiscountKind"];
            /** @description The promo code. */
            code: null | string;
            /** @description Why a staff member gave it. */
            reason: null | string;
            /** @description The amount off. */
            amount: components["schemas"]["Money"];
        };
        /**
         * @description What a line of an order is for. Charges are lines too, so one way of taxing covers everything (D9.4 (2)).
         * @enum {unknown}
         */
        OrderLineKind: "item" | "combo" | "comboPart" | "deliveryFee" | "surcharge";
        /** @description A line of an order, as it was sold. A combo's amounts include its parts, whose own are their shares of them. */
        OrderLineResponse: {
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
            /** @description The price of one, with its choices. */
            unitPrice: components["schemas"]["Money"];
            /** @description The price of all of them, before its discount. */
            total: components["schemas"]["Money"];
            /** @description Its share of the order's discounts. */
            discount: components["schemas"]["Money"];
        };
        /** @description One page of a store's orders, newest first. */
        OrderPageResponse: {
            /**
             * Format: uuid
             * @description The store.
             */
            storeId: string;
            /** @description Its name. */
            storeName: string;
            /** @description The orders. */
            orders: components["schemas"]["OrderSummaryResponse"][];
            /** @description Pass as `cursor` for the next page; null on the last page. */
            nextCursor: null | string;
        };
        /** @description A payment made or started for an order. Never holds a card number. */
        OrderPaymentResponse: {
            /** @description Where it is. */
            state: components["schemas"]["PaymentState"];
            /** @description The amount asked. */
            amount: components["schemas"]["Money"];
            /** @description How it was paid, such as card. */
            method: null | string;
            /** @description The card's brand. */
            cardBrand: null | string;
            /** @description The card's last four digits. */
            cardLast4: null | string;
            /**
             * Format: date-time
             * @description When the money was taken.
             */
            paidAt: unknown;
        };
        /** @description A line to give back. */
        OrderRefundLineRequest: {
            /**
             * Format: uuid
             * @description The line.
             */
            lineId?: string;
            /**
             * Format: int32
             * @description How many, from 1 to what is left of it.
             */
            quantity?: number;
        };
        /** @description A line's part of a refund. */
        OrderRefundLineResponse: {
            /**
             * Format: uuid
             * @description The line.
             */
            lineId: string;
            /**
             * Format: int32
             * @description How many; 0 for its share of an amount.
             */
            quantity: number;
            /** @description What went back for it, tax included. For a combo it has the amounts of its parts in it, which are listed as well: to add the lines up, leave out each part whose combo is listed. */
            amount: components["schemas"]["Money"];
        };
        /** @description What a refund would give back. */
        OrderRefundPreviewResponse: {
            /** @description All of it, tax and tip included. */
            amount: components["schemas"]["Money"];
            /** @description The tax in it. */
            tax: components["schemas"]["Money"];
            /** @description The tip in it. */
            tip: components["schemas"]["Money"];
            /** @description Each line's part of it. */
            lines: components["schemas"]["OrderRefundLineResponse"][];
        };
        /** @description Money to give back for a paid order. */
        OrderRefundRequest: {
            kind?: null | components["schemas"]["RefundKind"];
            /** @description For `lines`: which, and how many of each. Each goes back with its discount and tax share, and a combo with what is left of its parts. */
            lines?: null | components["schemas"]["OrderRefundLineRequest"][];
            amount?: null | components["schemas"]["Money"];
            tip?: null | components["schemas"]["Money"];
            reason?: null | components["schemas"]["RefundReason"];
            /** @description More about it, in up to 160 characters. The customer doesn't see it. */
            note?: null | string;
            /** @description Whether to cancel the order with it: only with `full`, and before anyone started to prepare it. */
            cancelOrder?: boolean;
        };
        /** @description Money given back. */
        OrderRefundResponse: {
            /**
             * Format: uuid
             * @description The refund.
             */
            id: string;
            /** @description `pending` until the payment provider confirms it, and `failed` when the money stayed with the restaurant. */
            status: components["schemas"]["RefundStatus"];
            /** @description All of it, tax and tip included. */
            amount: components["schemas"]["Money"];
            /** @description The tax in it. */
            tax: components["schemas"]["Money"];
            /** @description The tip in it. */
            tip: components["schemas"]["Money"];
            /** @description Why; `unusedPayment` is a payment that came too late, which goes back by itself and isn't in the order's own refunded amount. */
            reason: components["schemas"]["RefundReason"];
            /** @description More about the reason. */
            note: null | string;
            /**
             * Format: date-time
             * @description When it was asked for.
             */
            at: unknown;
            /** @description The staff member who gave it; null when it went back by itself. */
            byName: null | string;
            /** @description Each line's part of it. */
            lines: components["schemas"]["OrderRefundLineResponse"][];
        };
        /** @description Everything about an order. Its customer's details are null once erased. */
        OrderResponse: {
            /**
             * Format: uuid
             * @description The order.
             */
            id: string;
            /**
             * Format: uuid
             * @description The store.
             */
            storeId: string;
            /** @description Its name. */
            storeName: string;
            /**
             * Format: int32
             * @description What people call it by; it starts again at 1 every trading day.
             */
            number: number;
            /**
             * Format: date
             * @description The trading day it counts towards.
             */
            businessDate: string;
            /**
             * Format: date-time
             * @description When it was placed.
             */
            placedAt: unknown;
            /** @description Where it comes from. */
            source: components["schemas"]["OrderSource"];
            /** @description How the customer gets it. */
            type: components["schemas"]["OrderType"];
            /** @description Where it is. */
            status: components["schemas"]["OrderStatus"];
            /** @description What has been paid, or given back. */
            paymentStatus: components["schemas"]["PaymentStatus"];
            /**
             * Format: date-time
             * @description When the customer wants to pick it up; null for as soon as possible.
             */
            pickupAt: unknown;
            /** @description The table to bring it to. */
            tableNumber: null | string;
            /** @description Who ordered. */
            customer: components["schemas"]["OrderCustomerResponse"];
            address: null | components["schemas"]["OrderAddressResponse"];
            /** @description What the customer wants the store or the driver to know. */
            instructions: null | string;
            /** @description Whether the customer's details were erased. */
            detailsErased: boolean;
            /** @description What was sold, charges such as the delivery fee included. */
            lines: components["schemas"]["OrderLineResponse"][];
            /** @description What was taken off. */
            discounts: components["schemas"]["OrderDiscountResponse"][];
            /** @description Each tax on the whole order. */
            taxes: components["schemas"]["OrderTaxResponse"][];
            /** @description Whether the taxes are inside the amounts, not on top. */
            pricesIncludeTax: boolean;
            /** @description The items, before charges, discounts, tax and tip. */
            subtotal: components["schemas"]["Money"];
            /** @description What the store charges besides the food. */
            charges: components["schemas"]["Money"];
            /** @description All discounts together. */
            discount: components["schemas"]["Money"];
            /** @description All taxes together. */
            tax: components["schemas"]["Money"];
            /** @description The tip. */
            tip: components["schemas"]["Money"];
            /** @description What the customer pays. */
            total: components["schemas"]["Money"];
            /** @description What was given back, or is on its way back. */
            refunded: components["schemas"]["Money"];
            /** @description What was given back, in order: the ones on their way and the ones that failed too. */
            refunds: components["schemas"]["OrderRefundResponse"][];
            /** @description The payments made or started for it. */
            payments: components["schemas"]["OrderPaymentResponse"][];
            /** @description Every status it had, in order. */
            history: components["schemas"]["OrderStepResponse"][];
            /** @description The statuses it can be given next. */
            nextStatuses: components["schemas"]["OrderStatus"][];
            /** @description Whether you can give it one. */
            canChange: boolean;
            /** @description Why you can't; null when you can. */
            readOnlyReason: null | string;
            /** @description Whether you can take something off: it isn't paid yet, and you have the permission. */
            canDiscount: boolean;
            /** @description Whether you can give money back: some of what was paid is left, and you have the permission. */
            canRefund: boolean;
            /** @description Whether a full refund can cancel it: it is paid, nobody has started on it, and you have the permission. Also when all of its money went back before. */
            canCancel: boolean;
            /** @description Its version, to send in If-Match when taking something off or giving money back. */
            etag: string;
        };
        /**
         * @description Where an order comes from (D25.2). A table QR code is OrderSource.Web with a table number.
         * @enum {unknown}
         */
        OrderSource: "web" | "pos" | "kiosk" | "app" | "marketplace";
        /**
         * @description Where an order is on its way to the customer. The payment has a status of its own (D9.4 (5)).
         * @enum {unknown}
         */
        OrderStatus: "awaitingPayment" | "paid" | "preparing" | "ready" | "completed" | "outForDelivery" | "delivered" | "cancelled" | "expired";
        /** @description The status to give an order. */
        OrderStatusRequest: {
            status?: null | components["schemas"]["OrderStatus"];
            expectedStatus?: null | components["schemas"]["OrderStatus"];
        };
        /** @description A step in an order's life. */
        OrderStepResponse: {
            /** @description The status it got. */
            to: components["schemas"]["OrderStatus"];
            /**
             * Format: date-time
             * @description When.
             */
            at: unknown;
            /** @description What kind of actor did it. */
            actorType: components["schemas"]["ActorType"];
            /** @description The staff member's name, or Platform Support; null for anyone else. */
            actorName: null | string;
        };
        /** @description An order in a list. */
        OrderSummaryResponse: {
            /**
             * Format: uuid
             * @description The order.
             */
            id: string;
            /**
             * Format: int32
             * @description What people call it by; it starts again at 1 every trading day.
             */
            number: number;
            /**
             * Format: date
             * @description The trading day it counts towards.
             */
            businessDate: string;
            /**
             * Format: date-time
             * @description When it was placed.
             */
            placedAt: unknown;
            /** @description Where it comes from. */
            source: components["schemas"]["OrderSource"];
            /** @description How the customer gets it. */
            type: components["schemas"]["OrderType"];
            /** @description Where it is. */
            status: components["schemas"]["OrderStatus"];
            /** @description What has been paid, or given back. */
            paymentStatus: components["schemas"]["PaymentStatus"];
            /** @description Whether a refund failed and no later one took its place, so the customer still has to get the money. */
            refundFailed: boolean;
            /** @description Who ordered; null when nobody gave a name or it was erased. */
            customerName: null | string;
            /** @description Whether the customer's details were erased. */
            detailsErased: boolean;
            /** @description The table to bring it to. */
            tableNumber: null | string;
            /**
             * Format: date-time
             * @description When the customer wants to pick it up; null for as soon as possible.
             */
            pickupAt: unknown;
            /** @description What the customer pays. */
            total: components["schemas"]["Money"];
            /** @description Its version. */
            etag: string;
        };
        /** @description A tax on the whole order. */
        OrderTaxResponse: {
            /** @description Its name on the receipt. */
            name: string;
            /**
             * Format: double
             * @description The rate, such as 0.0825.
             */
            rate: number;
            /** @description The tax. */
            amount: components["schemas"]["Money"];
        };
        /**
         * @description How the customer gets the food.
         * @enum {unknown}
         */
        OrderType: "dineIn" | "pickup" | "delivery";
        /** @description A device's new pairing code: shown once, never stored. */
        PairingCodeResponse: {
            /** @description The 8-character code to type on the device. */
            code: string;
            /**
             * Format: date-time
             * @description When the code stops working.
             */
            expiresAt: unknown;
            /** @description The device, now waiting to pair. */
            device: components["schemas"]["DeviceResponse"];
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
        /** @description The platform payment account for the restaurant's market (D10.1). */
        PaymentAccountResponse: {
            /** @description The market the account serves. */
            market: components["schemas"]["Market"];
            /** @description The payment provider. */
            provider: string;
            /** @description Test or live payments. */
            mode: components["schemas"]["PaymentMode"];
            /** @description The account's default ISO 4217 code; a restaurant may trade in another currency of its market. */
            currency: string;
        };
        /**
         * @description Whether a payment account takes test payments or real ones.
         * @enum {unknown}
         */
        PaymentMode: "test" | "live";
        /** @description The restaurant's payment account and the payment settings of the stores you work in. */
        PaymentSettingsResponse: {
            /** @description The platform account payments go to. */
            account: components["schemas"]["PaymentAccountResponse"];
            /** @description The restaurant's currency, which amounts such as the delivery fee are in. */
            currency: string;
            /** @description What the demo does with payments, to show beside the settings. */
            notice: string;
            /** @description Each store's settings, by name. */
            stores: components["schemas"]["StorePaymentSettingsResponse"][];
            /** @description Whether you can change them. */
            canChange: boolean;
            /** @description Why you can't, when you can't. */
            readOnlyReason: null | string;
        };
        /**
         * @description Where a payment is at the provider.
         * @enum {unknown}
         */
        PaymentState: "pending" | "processing" | "succeeded" | "cancelled" | "mismatched" | "unused";
        /**
         * @description What has been paid for an order, and given back.
         * @enum {unknown}
         */
        PaymentStatus: "unpaid" | "paid" | "partiallyRefunded" | "refunded";
        /** @description A ready-made dish to add to the menu as it is. */
        PresetDishResponse: {
            /** @description The dish's key, to send when adding it. */
            key: string;
            /** @description Its name. */
            name: string;
            /** @description What it is. */
            description: string;
            /** @description A price to start from. */
            suggestedPrice: components["schemas"]["Money"];
            /**
             * Format: uuid
             * @description How it is taxed.
             */
            taxCategoryId: string;
            /** @description What it suits or warns about. */
            dietaryTags: components["schemas"]["DietaryTag"][];
            /** @description The preset image it comes with. */
            imageKey: string;
            /** @description Whether the menu already has an item with its name. */
            onMenu: boolean;
        };
        /** @description A ready-made image for an item. */
        PresetImageResponse: {
            /** @description The image's key, to send when saving an item with it. */
            key: string;
            /** @description What it shows. */
            name: string;
            /** @description Where to get it. */
            url: string;
        };
        /** @description A preset dish to add. It brings its own name, description, tax category and dietary tags. */
        PresetItemRequest: {
            /** @description The dish's key. Required. */
            presetKey?: null | string;
            basePrice?: null | components["schemas"]["Money"];
            /** @description The categories it goes in; empty for none. Required. */
            categoryIds?: null | string[];
        };
        ProblemDetails: {
            type?: null | string;
            title?: null | string;
            /** Format: int32 */
            status?: null | number;
            detail?: null | string;
            instance?: null | string;
        };
        /** @description What was sold, without tax. */
        ProductAmountsResponse: {
            /**
             * Format: int32
             * @description How many were sold.
             */
            sold: number;
            /**
             * Format: int32
             * @description How many of them were given back.
             */
            returned: number;
            /** @description With the choices, before discounts. */
            grossSales: components["schemas"]["Money"];
            /** @description What was taken off. */
            discounts: components["schemas"]["Money"];
            /** @description What was given back, on the day it was given back. */
            refunds: components["schemas"]["Money"];
            /** @description Gross sales less discounts and refunds. */
            netSales: components["schemas"]["Money"];
        };
        /** @description The sales of each item. */
        ProductReportResponse: {
            /**
             * Format: date
             * @description The first trading day.
             */
            from: string;
            /**
             * Format: date
             * @description The last trading day.
             */
            to: string;
            /**
             * Format: date-time
             * @description Up to when changes to orders are counted. Null when the older days aren't added up yet.
             */
            changesUpTo: unknown;
            /** @description The items, apart for each currency something was sold in. */
            currencies: components["schemas"]["CurrencyProductsResponse"][];
        };
        /** @description One item. */
        ProductRowResponse: {
            /**
             * Format: uuid
             * @description The item.
             */
            menuItemId: string;
            /** @description Its name now. */
            name: string;
            /** @description What was sold of it. */
            amounts: components["schemas"]["ProductAmountsResponse"];
        };
        /** @description What was sold of one item. */
        ProductSalesResponse: {
            /**
             * Format: uuid
             * @description The item.
             */
            menuItemId: string;
            /** @description Its name now. */
            name: string;
            /**
             * Format: int32
             * @description How many were sold, less how many were given back.
             */
            quantity: number;
            /** @description Gross sales less discounts and refunds, without tax. */
            netSales: components["schemas"]["Money"];
        };
        /** @description What a promo code is and asks for. */
        PromoCodeRequest: {
            /** @description 3 to 40 letters, digits and hyphens. Required. */
            code?: null | string;
            /**
             * Format: int32
             * @description The percent off, from 1 to 99. Send this or an amount.
             */
            percent?: null | number;
            amountOff?: null | components["schemas"]["Money"];
            minimumOrder?: null | components["schemas"]["Money"];
            /**
             * Format: date
             * @description The first day it works; null for at once.
             */
            startsOn?: null | string;
            /**
             * Format: date
             * @description The last day it works; null for no end.
             */
            endsOn?: null | string;
            /**
             * Format: int32
             * @description How many orders can use it, up to 100,000; null for any number.
             */
            maxUses?: null | number;
        };
        /** @description A promo code: a percent or an amount off the items of a whole order. */
        PromoCodeResponse: {
            /**
             * Format: uuid
             * @description The code's id.
             */
            id: string;
            /** @description What customers type, in any case. */
            code: string;
            /**
             * Format: int32
             * @description The percent off; null when it takes an amount off.
             */
            percent: null | number;
            amountOff: null | components["schemas"]["Money"];
            minimumOrder: null | components["schemas"]["Money"];
            /**
             * Format: date
             * @description The first day it works, on each store's calendar; null when it has none.
             */
            startsOn: null | string;
            /**
             * Format: date
             * @description The last day it works, on each store's calendar; null when it has none.
             */
            endsOn: null | string;
            /**
             * Format: int32
             * @description How many orders can use it; null for any number.
             */
            maxUses: null | number;
            /**
             * Format: int32
             * @description How many orders used it, or hold a use while they wait for their payment.
             */
            used: number;
            /** @description Whether this code can change; false for one that came with a shared demo restaurant. */
            canChange: boolean;
            /** @description The version to send in If-Match when changing it. */
            etag: string;
        };
        /** @description The restaurant's promo codes. */
        PromoCodesResponse: {
            /** @description The codes, by name. */
            promoCodes: components["schemas"]["PromoCodeResponse"][];
            /** @description The currency of their amounts. */
            currency: string;
            /** @description Whether you can add codes, and change those that allow it. */
            canChange: boolean;
            /** @description Why you can't, to show beside them; null when you can. */
            readOnlyReason: null | string;
        };
        /** @description What a store's receipts say. */
        ReceiptTextResponse: {
            /** @description Their title, such as Tax invoice. */
            title: string;
            /** @description What the tax number is called there; null where receipts show none. */
            taxIdLabel: null | string;
            /** @description The tax number; null until it is entered. */
            taxId: null | string;
            /** @description Whether you can change it. */
            canChange: boolean;
            /** @description Why you can't; null when you can. */
            readOnlyReason: null | string;
        };
        /** @description Recovery codes, shown only this once; each works once in place of a second factor. */
        RecoveryCodesResponse: {
            /** @description The codes; empty when the account kept the ones it had. */
            recoveryCodes: string[];
        };
        /** @enum {unknown} */
        RefundKind: "full" | "lines" | "amount" | null;
        /**
         * @description Why money was given back (D10.4 (2)).
         * @enum {unknown}
         */
        RefundReason: "wrongItem" | "quality" | "late" | "soldOut" | "customerRequest" | "other" | "unusedPayment";
        /** @description What was given back for one reason. */
        RefundReasonResponse: {
            /** @description Why. */
            reason: components["schemas"]["RefundReason"];
            /**
             * Format: int32
             * @description How many times money was given back.
             */
            count: number;
            /** @description For items, without tax: what the dashboard calls refunds. */
            items: components["schemas"]["Money"];
            /** @description For delivery fees and surcharges, without tax. */
            fees: components["schemas"]["Money"];
            /** @description The tax of both. */
            tax: components["schemas"]["Money"];
            /** @description The tips. */
            tips: components["schemas"]["Money"];
            /** @description All of it. */
            total: components["schemas"]["Money"];
        };
        /** @description What was given back and why, and what was taken off before paying. */
        RefundReportResponse: {
            /**
             * Format: date
             * @description The first trading day.
             */
            from: string;
            /**
             * Format: date
             * @description The last trading day.
             */
            to: string;
            /**
             * Format: date-time
             * @description Up to when changes to orders are counted.
             */
            changesUpTo: unknown;
            /** @description The amounts, apart for each currency. The restaurant's own is always there. */
            currencies: components["schemas"]["CurrencyRefundsResponse"][];
        };
        /**
         * @description Where a refund is at the provider.
         * @enum {unknown}
         */
        RefundStatus: "pending" | "succeeded" | "failed";
        /**
         * @description Where a report's figures are read from.
         * @enum {unknown}
         */
        ReportWay: "orders" | "columnstore" | "summaries";
        /** @description The sales figures. Every amount but Tax and Collected is without tax. */
        SalesFiguresResponse: {
            /**
             * Format: int32
             * @description Paid orders. Cancelled and expired ones don't count.
             */
            orders: number;
            /** @description The items with their choices, before discounts. */
            grossSales: components["schemas"]["Money"];
            /** @description What was taken off. */
            discounts: components["schemas"]["Money"];
            /** @description What was given back for items, on the day it was given back. */
            refunds: components["schemas"]["Money"];
            /**
             * Format: int32
             * @description How many times money was given back.
             */
            refundCount: number;
            /** @description Gross sales less discounts and refunds. */
            netSales: components["schemas"]["Money"];
            /** @description The tax, less what of it was given back. */
            tax: components["schemas"]["Money"];
            /** @description The tips, less what of them was given back. */
            tips: components["schemas"]["Money"];
            /** @description Delivery fees and surcharges, less what of them was given back. */
            fees: components["schemas"]["Money"];
            /** @description Net sales, tax, tips and fees together. */
            collected: components["schemas"]["Money"];
            averageOrder: null | components["schemas"]["Money"];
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
        /** @description New security settings for this restaurant. */
        SecuritySettingsRequest: {
            /** @description Whether every member must use MFA. */
            requireStaffMfa: boolean;
        };
        /** @description This restaurant's security settings. */
        SecuritySettingsResponse: {
            /** @description Whether every member must use MFA; members without it set it up at their next sign-in. */
            requireStaffMfa: boolean;
            /** @description Whether you can change the settings. */
            canChange: boolean;
            /** @description Why you can't, to show next to the settings; null when you can. */
            readOnlyReason: null | string;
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
        /** @description What a store's receipts say. */
        SetReceiptRequest: {
            /** @description Their title, up to 40 characters on one line. Required. */
            title: null | string;
            /** @description The tax number, with or without spaces; null or blank for none. */
            taxId?: null | string;
        };
        /** @description A tax's rate from a date on. */
        SetTaxRateRequest: {
            /** @description One of the store's taxes. Required. */
            code?: null | string;
            /**
             * Format: double
             * @description The rate in percent, 0 to 50 with up to 4 decimals. Required.
             */
            percent?: null | number;
            /** @description What it taxes, at least one. Required. */
            appliesTo?: null | components["schemas"]["TaxCategoryKind"][];
            /**
             * Format: date
             * @description The first date it applies, today at the store or later. Required.
             */
            from?: null | string;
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
        /** @description That something is sold out. */
        SoldOutRequest: {
            /**
             * Format: int32
             * @description How many hours from now it is back in stock by itself, 1 to 168; null until someone says so.
             */
            forHours?: null | number;
        };
        /** @description That a store has run out of something. */
        SoldOutResponse: {
            /**
             * Format: date-time
             * @description When it is back in stock by itself; null when someone has to say so.
             */
            until: unknown;
            /** @description The name of the member who marked it; null for platform support. */
            setBy: null | string;
        };
        /** @description What was sold through one source. */
        SourceSalesResponse: {
            source: components["schemas"]["OrderSource"];
            netSales: components["schemas"]["Money"];
            /** Format: int32 */
            orders: number;
        };
        /** @description What to compare. */
        StartComparisonRequest: {
            /** @description days, products or taxes. */
            report: string;
            /**
             * Format: int32
             * @description 1 or 3, back from the last day with sales.
             */
            years: number;
        };
        /** @description A store's whole week and its closeout hour; send both. */
        StoreHoursRequest: {
            /**
             * Format: int32
             * @description The local hour, 0 to 11, that ends a trading day. Required.
             */
            closeoutHour?: null | number;
            /** @description Up to three periods a day, none overlapping. An empty list has the store closed every day. Required. */
            periods?: null | components["schemas"]["StorePeriodRequest"][];
        };
        /** @description When a store is open and when its trading day ends. */
        StoreHoursResponse: {
            /**
             * Format: uuid
             * @description The store.
             */
            storeId: string;
            /** @description Its name. */
            storeName: string;
            /** @description The IANA time zone every time here is in. */
            timeZone: string;
            /** @description When it opens and closes, Monday first; a day without any is closed. */
            periods: components["schemas"]["StorePeriodResponse"][];
            /** @description Whether these hours have it open now. */
            isOpen: boolean;
            /**
             * Format: int32
             * @description The local hour, 0 to 11, that ends a trading day: sales before it count towards the day before.
             */
            closeoutHour: number;
            closeoutChange: null | components["schemas"]["CloseoutChangeResponse"];
            /** @description Whether you can change these. */
            canChange: boolean;
            /** @description Why you can't, to show beside them; null when you can. */
            readOnlyReason: null | string;
            /** @description The version to send in If-Match when changing them. */
            etag: string;
        };
        /** @description What a store changes about an item. Send all of it; an empty price or place goes back to the shared menu's. */
        StoreMenuItemRequest: {
            price?: null | components["schemas"]["Money"];
            /** @description Whether the store hides the item. Required. */
            isHidden?: null | boolean;
            /**
             * Format: int32
             * @description The item's place in each of its categories at this store, from 0 to 1000, lowest first; null uses the shared place.
             */
            sortOrder?: null | number;
        };
        /** @description A menu item at one store. */
        StoreMenuItemResponse: {
            /**
             * Format: uuid
             * @description The item.
             */
            menuItemId: string;
            /** @description Its name. */
            name: string;
            /** @description The price at stores without their own. */
            basePrice: components["schemas"]["Money"];
            price: null | components["schemas"]["Money"];
            /** @description The store doesn't offer it. */
            isHidden: boolean;
            /**
             * Format: int32
             * @description Its place in each of its categories at this store; null uses the shared place.
             */
            sortOrder: null | number;
            soldOut: null | components["schemas"]["SoldOutResponse"];
            /** @description The version to send in If-Match when changing the price, hiding or place. */
            etag: string;
        };
        /** @description The shared menu as one store sells it, and whether you can change that. */
        StoreMenuResponse: {
            /**
             * Format: uuid
             * @description The store.
             */
            storeId: string;
            /** @description Its name. */
            storeName: string;
            /** @description The currency of every price. */
            currency: string;
            /** @description Whether you can change the store's prices, hiding and sold-out marks. */
            canChange: boolean;
            /** @description Why you can't, to show beside it; null when you can. */
            readOnlyReason: null | string;
            /** @description Every item, by name. */
            items: components["schemas"]["StoreMenuItemResponse"][];
            /** @description Every modifier option, by its group's name and then in order. */
            options: components["schemas"]["StoreModifierOptionResponse"][];
            /** @description The items customers can't order because a choice they need has too few options left. */
            lacking: components["schemas"]["LackingItemResponse"][];
        };
        /** @description What a store changes about a modifier option. Send all of it; an empty price goes back to the shared menu's. */
        StoreModifierOptionRequest: {
            priceDelta?: null | components["schemas"]["Money"];
            /** @description Whether the store hides the option. Required. */
            isHidden?: null | boolean;
        };
        /** @description A modifier option at one store. */
        StoreModifierOptionResponse: {
            /**
             * Format: uuid
             * @description The option.
             */
            modifierOptionId: string;
            /**
             * Format: uuid
             * @description The group it is in.
             */
            modifierGroupId: string;
            /** @description The group's name. */
            modifierGroupName: string;
            /** @description The option's name. */
            name: string;
            /**
             * Format: uuid
             * @description The item it stands for in a combo; one that isn't in items was archived. The option can't be had while the store hides that item or is out of it. Null for a plain choice.
             */
            linkedMenuItemId: null | string;
            /** @description What it adds at stores without their own price for it. */
            basePriceDelta: components["schemas"]["Money"];
            priceDelta: null | components["schemas"]["Money"];
            /** @description The store doesn't offer it. */
            isHidden: boolean;
            soldOut: null | components["schemas"]["SoldOutResponse"];
            /** @description The version to send in If-Match when changing the price or hiding. */
            etag: string;
        };
        /** @description All of a store's ordering settings; every one is required. */
        StoreOrderingRequest: {
            /** @description The storefront takes pickup orders for as soon as possible. */
            webPickup?: null | boolean;
            /** @description Storefront customers can choose a pickup time. Only while bool? StoreOrderingRequest.WebPickup is on. */
            webScheduledPickup?: null | boolean;
            /** @description The storefront takes delivery orders. */
            webDelivery?: null | boolean;
            /** @description Guests can order from their table with its QR code. */
            webTable?: null | boolean;
            /** @description The POS takes dine-in orders. */
            posDineIn?: null | boolean;
            /** @description The POS takes takeaway orders. */
            posPickup?: null | boolean;
            /** @description Kiosks take dine-in orders. */
            kioskDineIn?: null | boolean;
            /** @description Kiosks take takeaway orders. */
            kioskPickup?: null | boolean;
            /**
             * Format: int32
             * @description How long an order takes to make, from 5 to 120 minutes.
             */
            prepMinutes?: null | number;
            /**
             * Format: int32
             * @description The length of a pickup slot: 10, 15, 20, 30 or 60 minutes.
             */
            slotMinutes?: null | number;
            /**
             * Format: int32
             * @description How many scheduled orders one slot takes, from 1 to 100.
             */
            ordersPerSlot?: null | number;
        };
        /** @description Which orders a store takes, and how fast it makes them. */
        StoreOrderingResponse: {
            /**
             * Format: uuid
             * @description The store.
             */
            storeId: string;
            /** @description Its name. */
            storeName: string;
            /** @description The storefront takes pickup orders for as soon as possible. */
            webPickup: boolean;
            /** @description Storefront customers can choose a pickup time. */
            webScheduledPickup: boolean;
            /** @description The storefront takes delivery orders. */
            webDelivery: boolean;
            /** @description Guests can order from their table with its QR code. */
            webTable: boolean;
            /** @description The POS takes dine-in orders. */
            posDineIn: boolean;
            /** @description The POS takes takeaway orders. */
            posPickup: boolean;
            /** @description Kiosks take dine-in orders. */
            kioskDineIn: boolean;
            /** @description Kiosks take takeaway orders. */
            kioskPickup: boolean;
            /**
             * Format: int32
             * @description How long an order takes to make.
             */
            prepMinutes: number;
            /**
             * Format: int32
             * @description The length of a pickup slot.
             */
            slotMinutes: number;
            /**
             * Format: int32
             * @description How many scheduled orders one slot takes.
             */
            ordersPerSlot: number;
            /** @description Whether you can change these. */
            canChange: boolean;
            /** @description Why you can't, to show beside them; null when you can. */
            readOnlyReason: null | string;
            /** @description The version to send in If-Match when changing them. */
            etag: string;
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
        /** @description One stretch of the week when the store is open. */
        StorePeriodRequest: {
            day?: null | components["schemas"]["DayOfWeek"];
            /** @description When it opens in the store's own time, as HH:mm. Required. */
            opensAt?: null | string;
            /** @description When it closes, as HH:mm: the next day when it isn't after the opening time. Required. */
            closesAt?: null | string;
        };
        /** @description One stretch of the week when a store is open. */
        StorePeriodResponse: {
            /** @description The day it opens. */
            day: components["schemas"]["DayOfWeek"];
            /** @description When it opens, as HH:mm. */
            opensAt: string;
            /** @description When it closes, as HH:mm. It is the next day when it isn't after the opening time, so equal times are 24 hours. */
            closesAt: string;
        };
        /** @description What one store sold. */
        StoreSalesResponse: {
            /** Format: uuid */
            storeId: string;
            name: string;
            netSales: components["schemas"]["Money"];
            /** Format: int32 */
            orders: number;
        };
        /** @description A surcharge on Sundays, listed holidays or both. */
        StoreSurchargeRequest: {
            /** @description What customers and receipts see, up to 40 characters. Required. */
            name?: null | string;
            /**
             * Format: double
             * @description What it adds to the items, from 0.01 to 25 percent. Required.
             */
            percent?: null | number;
            /** @description Whether it applies every Sunday. */
            onSundays?: boolean;
            /** @description The holidays it applies on, up to 40 different dates. */
            dates?: null | string[];
        };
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
        /** @description A table's name. */
        StoreTableRequest: {
            /** @description What the table says; up to 20 characters, and no other table of the store has it. Required. */
            name?: null | string;
        };
        /** @description A table and the link on its QR code. */
        StoreTableResponse: {
            /**
             * Format: uuid
             * @description The table.
             */
            id: string;
            /** @description What the table says, such as 12 or Patio 3. */
            name: string;
            /** @description The address its QR code holds. Its token stands after the #, so it never reaches a server's log. */
            link: string;
            /** @description The version to send in If-Match when changing it. */
            etag: string;
        };
        /** @description A store's tables. */
        StoreTablesResponse: {
            /**
             * Format: uuid
             * @description The store.
             */
            storeId: string;
            /** @description Its name. */
            storeName: string;
            /** @description Its tables by name, with 2 before 10. */
            tables: components["schemas"]["StoreTableResponse"][];
            /** @description Whether you can change them. */
            canChange: boolean;
            /** @description Why you can't, to show beside them; null when you can. */
            readOnlyReason: null | string;
        };
        /** @description What a store charges and when each rate applies. */
        StoreTaxesResponse: {
            /**
             * Format: uuid
             * @description The store.
             */
            storeId: string;
            /** @description Its name. */
            storeName: string;
            /** @description Whether its menu prices already hold the tax. */
            pricesIncludeTax: boolean;
            /**
             * Format: date
             * @description Today's date at the store.
             */
            today: string;
            /** @description What to say beside the rates: they are the demo's. */
            notice: string;
            /** @description Each tax it charges now or will charge; empty until it starts from a preset. */
            taxes: components["schemas"]["StoreTaxResponse"][];
            /** @description The presets for its market and currency. */
            presets: components["schemas"]["TaxPresetResponse"][];
            receipt: null | components["schemas"]["ReceiptTextResponse"];
            /** @description Whether you can change these. */
            canChange: boolean;
            /** @description Why you can't, to show beside them; null when you can. */
            readOnlyReason: null | string;
            /** @description The version to send in If-Match when changing them. */
            etag: string;
        };
        /** @description One tax a store charges and files by itself. */
        StoreTaxResponse: {
            /** @description Which tax it is, the same through all its rates. */
            code: string;
            /** @description What receipts call it. */
            name: string;
            current: null | components["schemas"]["TaxRateResponse"];
            /** @description Changes that haven't started, earliest first. */
            scheduled: components["schemas"]["TaxRateResponse"][];
        };
        /** Format: binary */
        Stream: string;
        /** @description The code from the admin app's link. */
        SupportSignInRequest: {
            /** @description The `code` from the link's fragment. */
            code: string;
        };
        /**
         * @description How something sold is taxed; each tax applies to some of these (D10.5).
         * @enum {unknown}
         */
        TaxCategoryKind: "preparedFood" | "softDrink" | "nonTaxable" | "deliveryFee" | "surcharge";
        /** @description How something on the menu is taxed. */
        TaxCategoryResponse: {
            /**
             * Format: uuid
             * @description The tax category's id.
             */
            id: string;
            /** @description Which category it is. */
            kind: components["schemas"]["TaxCategoryKind"];
            /** @description What to call it. */
            name: string;
        };
        /** @description The taxes of a place, to start from. */
        TaxPresetResponse: {
            /** @description What to send to apply it. */
            key: string;
            /** @description The place. */
            name: string;
        };
        /** @description A tax's rate from a date on. */
        TaxRateResponse: {
            /**
             * Format: uuid
             * @description The id to cancel it by, before it starts.
             */
            id: string;
            /**
             * Format: double
             * @description The rate in percent.
             */
            percent: number;
            /** @description What it taxes. */
            appliesTo: components["schemas"]["TaxCategoryKind"][];
            /**
             * Format: date
             * @description The first date it applies.
             */
            from: string;
            /** @description Where the rate comes from; null when the restaurant entered it. */
            sourceUrl: null | string;
            /**
             * Format: date
             * @description When it was last compared with its source; null when the restaurant entered it.
             */
            checkedOn: null | string;
        };
        /** @description What was charged of each tax. */
        TaxReportResponse: {
            /**
             * Format: date
             * @description The first trading day.
             */
            from: string;
            /**
             * Format: date
             * @description The last trading day.
             */
            to: string;
            /**
             * Format: date-time
             * @description Up to when changes to orders are counted. Null when the older days aren't added up yet.
             */
            changesUpTo: unknown;
            /** @description The taxes, apart for each currency something was taxed in. */
            currencies: components["schemas"]["CurrencyTaxesResponse"][];
        };
        /** @description One tax at one rate. */
        TaxRowResponse: {
            /** @description Which tax it is. */
            code: string;
            /** @description What receipts call it. */
            name: string;
            /**
             * Format: double
             * @description The rate as a fraction.
             */
            rate: number;
            /** @description The sales it is on, without tax and less what was given back. */
            taxableSales: components["schemas"]["Money"];
            /** @description What was charged. */
            collected: components["schemas"]["Money"];
            /** @description What of it was given back. */
            refunded: components["schemas"]["Money"];
            /** @description What is left. */
            left: components["schemas"]["Money"];
        };
        /** @description What was charged of one tax, less what was given back. */
        TaxSalesResponse: {
            /** @description Which tax it is. */
            code: string;
            /** @description What receipts call it. */
            name: string;
            /**
             * Format: double
             * @description The rate as a fraction.
             */
            rate: number;
            /** @description The tax. */
            tax: components["schemas"]["Money"];
        };
        /** @description What sold the most in a period. */
        TopProductsResponse: {
            /**
             * Format: date
             * @description The first trading day.
             */
            from: string;
            /**
             * Format: date
             * @description The last trading day.
             */
            to: string;
            /**
             * Format: date-time
             * @description Up to when changes to orders are counted. Null when the older days aren't added up yet.
             */
            changesUpTo: unknown;
            /** @description The items, the most first, for one currency after the other. */
            products: components["schemas"]["ProductSalesResponse"][];
        };
        /** @description One step of the trend. */
        TrendPointResponse: {
            /**
             * Format: date
             * @description Its first trading day.
             */
            start: string;
            /**
             * Format: int32
             * @description The hour on the store's clock, 0 to 23, when the steps are hours. They come in the order of the trading day.
             */
            hour: null | number;
            /** @description The step isn't over yet, or the period has only a part of it. */
            isPartial: boolean;
            /** @description Its net sales. */
            netSales: components["schemas"]["Money"];
            /**
             * Format: int32
             * @description Its paid orders.
             */
            orders: number;
        };
        /**
         * @description How long a step of the trend is.
         * @enum {unknown}
         */
        TrendStep: "hour" | "day" | "month";
        /** @description What was sold as one order type. */
        TypeSalesResponse: {
            type: components["schemas"]["OrderType"];
            netSales: components["schemas"]["Money"];
            /** Format: int32 */
            orders: number;
        };
        /** @description A device's name and settings. Each field is required; they are nullable so an unknown device answers 404 first. */
        UpdateDeviceRequest: {
            /** @description What staff call it; up to 100 characters. Required. */
            name?: null | string;
            /** @description POS: whether it takes cash. Required. */
            allowCash?: null | boolean;
            /**
             * Format: int32
             * @description Kiosk: seconds without a touch before it starts over, 15 to 600. Required.
             */
            idleResetSeconds?: null | number;
            /** @description The card reader linked to it, such as a Stripe Terminal reader id; empty for none. */
            readerId?: null | string;
        };
        /** @description A store's payment settings. Each field but the surcharge is required; they are nullable so an unknown store answers 404 first. */
        UpdateStorePaymentSettingsRequest: {
            /** @description The storefront takes cards. */
            webCard?: null | boolean;
            /** @description The storefront takes wallets such as Apple Pay and Google Pay. */
            webWallets?: null | boolean;
            /** @description POS terminals take cash. */
            posCash?: null | boolean;
            /** @description POS terminals take cards on a reader. */
            posCard?: null | boolean;
            /** @description Kiosks take cards on a reader. */
            kioskCard?: null | boolean;
            /** @description Customers are offered a tip. */
            tipsEnabled?: null | boolean;
            /** @description One to three different whole percents from 1 to 50, checked even with tips off. */
            tipPercentages?: null | number[];
            /**
             * Format: int64
             * @description The delivery fee in minor units of the restaurant's currency, 0 to 10000.
             */
            deliveryFeeMinor?: null | number;
            /** @description The currency the delivery fee is in. A save in one the restaurant no longer uses is refused. */
            currency?: null | string;
            surcharge?: null | components["schemas"]["StoreSurchargeRequest"];
        };
        /** @description What one way took. */
        WayResponse: {
            /** @description Where the figures were read from. */
            way: components["schemas"]["ReportWay"];
            /**
             * Format: double
             * @description The time of the middle run, in milliseconds.
             */
            medianMs: number;
            /** @description The time of each run, after one to warm up. */
            runsMs: number[];
            /**
             * Format: int64
             * @description The 8 KB pages it read.
             */
            pagesRead: number;
            /**
             * Format: int64
             * @description The rows it read to work out the report.
             */
            rowsRead: number;
            /**
             * Format: int32
             * @description The rows of the report.
             */
            rows: number;
            /**
             * Format: int32
             * @description How many of them aren't the same, to the cent, as those from the orders.
             */
            rowsThatDiffer: number;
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
