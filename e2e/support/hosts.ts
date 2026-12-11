const baseDomain = process.env.APP_BASE_DOMAIN || 'demo.localhost';
const httpsPort = process.env.APP_HTTPS_PORT;
const port = httpsPort && httpsPort !== '443' ? `:${httpsPort}` : '';

export const landingUrl = `https://${baseDomain}${port}`;
export const adminUrl = `https://admin.${baseDomain}${port}`;
export const tenantUrl = (slug: string) => `https://${slug}.${baseDomain}${port}`;
