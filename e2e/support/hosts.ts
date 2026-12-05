const baseDomain = process.env.APP_BASE_DOMAIN ?? 'demo.localhost';

export const landingUrl = `https://${baseDomain}`;
export const adminUrl = `https://admin.${baseDomain}`;
export const tenantUrl = (slug: string) => `https://${slug}.${baseDomain}`;
