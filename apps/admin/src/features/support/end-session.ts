import { platform } from '../../shared/api';
import type { SupportSession } from './support-query';
import type { useSupportWrite } from './use-support-write';

export function endSession(
  run: ReturnType<typeof useSupportWrite>['run'],
  session: SupportSession,
) {
  return run(
    () =>
      platform.POST('/api/platform/support-sessions/{id}/end', {
        params: { path: { id: session.id } },
      }),
    {
      done: `Ended the support session of ${session.adminName} in ${session.tenantName}.`,
      fallback: "Couldn't end the session. Try again.",
    },
  );
}
