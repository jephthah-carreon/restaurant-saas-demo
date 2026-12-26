import { isProblem, unreachableMessage } from '@demo/api-client/problems';
import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { Dialog } from '@demo/ui/dialog';
import { useQueryClient } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { backoffice } from '../../shared/api';
import { sessionQuery } from '../../shared/session';
import { useSession } from '../../shared/session-provider';
import { useWrite } from '../../shared/use-write';
import { SignInSteps } from '../sign-in/sign-in-steps';
import { customerName } from './customers-page';
import { customerQuery, customersKey, searchKey, type Customer } from './customers-query';

const focusOnMount = (node: HTMLElement | null) => node?.focus();

/** Erases a customer's details for good, after asking and, when the last sign-in is too long ago, after a new one. */
export function EraseCustomer({ customer }: { customer: Customer }) {
  const { me } = useSession();
  const queryClient = useQueryClient();
  const [step, setStep] = useState<'closed' | 'confirm' | 'sign-in'>('closed');
  const [announcement, setAnnouncement] = useState('');
  const status = useRef<HTMLParagraphElement>(null);
  const trigger = useRef<HTMLButtonElement>(null);
  const { run, busy, message, setMessage } = useWrite();
  // It reaches every store, so the API refuses it to a member who works in some of them.
  const canErase =
    !customer.isErased && me.permissions.includes('customers.erase') && me.stores.allStores;

  async function erase() {
    let isSignInTooOld = false;
    const erased = await run(
      async () => {
        const result = await backoffice.POST('/api/backoffice/customers/{customerId}/erase', {
          params: { path: { customerId: customer.id } },
        });
        isSignInTooOld = isProblem(result.error, 'auth.step_up_required');
        return result;
      },
      "Couldn't erase the details. Try again.",
      () => (isSignInTooOld ? '' : undefined),
    );
    if (isSignInTooOld) {
      setStep('sign-in');
    } else if (erased) {
      await forget();
      close('The details are erased.');
    }
  }

  /** Takes what was read about them out of the browser's memory too, and what was searched for, which can be their name. */
  async function forget() {
    queryClient.removeQueries({ queryKey: [...customersKey, 'list'] });
    queryClient.removeQueries({ queryKey: searchKey });
    queryClient.removeQueries({ queryKey: ['orders'] });
    // Written here as well, since reading them again can fail and would leave the details on the page.
    queryClient.setQueryData(customerQuery(customer.id).queryKey, {
      ...customer,
      name: null,
      email: null,
      phone: null,
      marketingConsent: false,
      isErased: true,
    });
    await queryClient.invalidateQueries({ queryKey: customersKey });
  }

  async function signedIn() {
    setStep('confirm');
    try {
      const now = await queryClient.fetchQuery({ ...sessionQuery(), staleTime: 0 });
      if (now.state === 'signed-in' && now.me.membershipId === me.membershipId) {
        await erase();
      } else if (now.state === 'signed-in') {
        close(`You are now signed in as ${now.me.displayName}, so nothing was erased.`);
      }
    } catch {
      setMessage(unreachableMessage);
    }
  }

  function close(outcome: string) {
    setAnnouncement(outcome);
    setStep('closed');
  }

  return (
    <>
      <p ref={status} tabIndex={-1} role="status" className="outline-none empty:hidden">
        {announcement}
      </p>
      {canErase && customer.eraseRefusal ? (
        <p className="text-muted-foreground text-sm">{customer.eraseRefusal}</p>
      ) : canErase ? (
        <Button
          ref={trigger}
          variant="secondary"
          className="self-start"
          onClick={() => {
            setMessage(undefined);
            setAnnouncement('');
            setStep('confirm');
          }}
        >
          Erase details
        </Button>
      ) : null}
      <Dialog.Root
        open={step !== 'closed'}
        disablePointerDismissal
        onOpenChange={(next) => {
          if (!next && !busy) {
            setStep('closed');
          }
        }}
      >
        <Dialog.Popup finalFocus={() => (announcement ? status.current : trigger.current)}>
          {step === 'sign-in' ? (
            <>
              <Dialog.Title>Confirm it&rsquo;s you</Dialog.Title>
              <Dialog.Description>
                Erasing needs a sign-in from the last 5 minutes. Sign in again to go on.
              </Dialog.Description>
              <SignInSteps onSignedIn={() => void signedIn()} />
              <Dialog.Close render={<Button variant="ghost" />}>Cancel</Dialog.Close>
            </>
          ) : (
            <>
              <Dialog.Title>Erase {customerName(customer)}?</Dialog.Title>
              <Dialog.Description>
                This can&rsquo;t be undone. Their name, email address, phone number, addresses,
                instructions, refund notes and the reasons staff gave for discounts go from here and
                from all their orders, in every store. The audit log keeps the reasons for
                discounts, and the internet address and browser each order was placed from. What was
                ordered, the amounts, items, taxes and payments stay, so your reports don&rsquo;t
                change. If they order again, they are a new customer.
              </Dialog.Description>
              {message ? <Banner.Danger>{message}</Banner.Danger> : null}
              <div className="flex justify-end gap-3">
                <Dialog.Close
                  ref={focusOnMount}
                  disabled={busy}
                  render={<Button variant="ghost" focusableWhenDisabled />}
                >
                  Cancel
                </Dialog.Close>
                <Button disabled={busy} focusableWhenDisabled onClick={() => void erase()}>
                  {busy ? 'Erasing…' : 'Erase details'}
                </Button>
              </div>
            </>
          )}
        </Dialog.Popup>
      </Dialog.Root>
    </>
  );
}
