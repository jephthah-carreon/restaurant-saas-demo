import { defineConfig, devices } from '@playwright/test';
import { landingUrl } from './support/hosts';

export default defineConfig({
  testDir: './tests',
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: 0,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: landingUrl,
    channel: process.env.CI ? undefined : 'chrome',
    // Locally Chrome trusts Caddy's root (deploy/trust-local-ca.ps1); CI runners and throwaway stacks don't have it.
    ignoreHTTPSErrors: !!process.env.CI || !!process.env.E2E_IGNORE_HTTPS_ERRORS,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [
    { name: 'desktop', use: { ...devices['Desktop Chrome'] } },
    {
      name: 'mobile-360',
      use: {
        ...devices['Desktop Chrome'],
        viewport: { width: 360, height: 800 },
        isMobile: true,
        hasTouch: true,
      },
    },
  ],
});
