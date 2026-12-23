import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, expect, test, vi } from 'vitest';
import { chicago, open, owner, problem, serve } from '../../test/serve';

const print = vi.fn();
beforeEach(() => {
  localStorage.clear();
  print.mockClear();
  vi.stubGlobal('print', print);
});
afterEach(() => vi.unstubAllGlobals());

const wait = { timeout: 10_000 };
const me = {
  'GET /api/backoffice/me': Response.json({
    ...owner,
    permissions: ['stores.read', 'stores.tables.write'],
    stores: { allStores: false, storeIds: [chicago.id], open: [chicago] },
  }),
};
const path = `/api/backoffice/stores/${chicago.id}/tables`;
const table = (name: string, extra: Record<string, unknown> = {}) => ({
  id: `0b0f7c1e-0000-4000-8000-0000000000${name.padStart(2, '0')}`,
  name,
  link: `https://harbor-grill.demo.localhost/table#t=k1.${name}`,
  etag: `"${name}-1"`,
  ...extra,
});
const one = table('1');
const two = table('2');
const tables = (rows: unknown[], extra: Record<string, unknown> = {}) =>
  Response.json({
    storeId: chicago.id,
    storeName: 'Chicago',
    tables: rows,
    canChange: true,
    readOnlyReason: null,
    ...extra,
  });
const row = (name: string) => screen.findByRole('listitem', { name: `Table ${name}` }, wait);

test('each table shows its code, and all of them print', async () => {
  const user = userEvent.setup();
  serve({ ...me, [`GET ${path}`]: tables([one, two]) });
  open('/manage/tables');

  const first = within(await row('1'));
  const second = within(await row('2'));
  const code = first.getByRole('img', { name: 'QR code for table 1' });
  expect(code.innerHTML).not.toBe(
    second.getByRole('img', { name: 'QR code for table 2' }).innerHTML,
  );
  expect(first.getByText('Chicago')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Tables' })).toHaveAttribute('aria-current', 'page');

  await user.click(screen.getByRole('button', { name: 'Print all codes' }));
  expect(print).toHaveBeenCalledTimes(1);
});

test('one table prints alone, and the next print has all of them again', async () => {
  const user = userEvent.setup();
  serve({ ...me, [`GET ${path}`]: tables([one, two]) });
  open('/manage/tables');
  const first = await row('1');
  const second = await row('2');
  print.mockImplementationOnce(() => {
    expect(first).toHaveClass('print:hidden');
    expect(second).not.toHaveClass('print:hidden');
  });

  await user.click(within(second).getByRole('button', { name: 'Print table 2' }));

  expect(print).toHaveBeenCalledTimes(1);
  fireEvent(window, new Event('afterprint'));
  expect(first).not.toHaveClass('print:hidden');
});

test('a table is added', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: [tables([]), tables([one])],
    [`POST ${path}`]: [
      problem(400, 'validation.failed', { errors: { Name: ['This name is taken.'] } }),
      Response.json(one, { status: 201 }),
    ],
  });
  open('/manage/tables');

  expect(await screen.findByText(/This store has no tables yet/, {}, wait)).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Print all codes' })).toBeNull();
  await user.click(screen.getByRole('button', { name: 'Add table' }));
  expect(await screen.findByText('Enter a name.')).toBeVisible();
  await user.type(screen.getByLabelText('Table name'), ' 1 ');
  await user.click(screen.getByRole('button', { name: 'Add table' }));
  expect(await screen.findByText('This name is taken.')).toBeVisible();
  await user.click(screen.getByRole('button', { name: 'Add table' }));

  expect(await screen.findByText('Table 1 added.')).toHaveFocus();
  expect(await row('1')).toBeVisible();
  expect(screen.getByLabelText('Table name')).toHaveValue('');
  expect(sent.filter(({ method }) => method === 'POST').at(-1)?.body).toEqual({ name: '1' });
});

test('a table is renamed', async () => {
  const user = userEvent.setup();
  let ifMatch: string | null = null;
  const patio = table('1', { name: 'Patio', etag: '"1-2"' });
  serve({
    ...me,
    [`GET ${path}`]: [tables([one]), tables([patio])],
    [`PUT ${path}/${one.id}`]: (request) => {
      ifMatch = request.headers.get('If-Match');
      return Response.json(patio);
    },
  });
  open('/manage/tables');

  await user.click(within(await row('1')).getByRole('button', { name: 'Rename table 1' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Rename table 1' }));
  await user.clear(dialog.getByLabelText('Table name'));
  await user.type(dialog.getByLabelText('Table name'), 'Patio');
  await user.click(dialog.getByRole('button', { name: 'Save name' }));

  expect(await screen.findByText('Table Patio saved.')).toHaveFocus();
  expect(await row('Patio')).toBeVisible();
  expect(ifMatch).toBe('"1-1"');
});

test('a name someone else changed offers a reload', async () => {
  const user = userEvent.setup();
  const ifMatches: (string | null)[] = [];
  const patio = table('1', { name: 'Patio', etag: '"1-2"' });
  serve({
    ...me,
    [`GET ${path}`]: [tables([one]), tables([patio])],
    [`PUT ${path}/${one.id}`]: (request) => {
      ifMatches.push(request.headers.get('If-Match'));
      return ifMatches.length === 1
        ? problem(412, 'request.precondition_failed')
        : Response.json(patio);
    },
  });
  open('/manage/tables');

  await user.click(within(await row('1')).getByRole('button', { name: 'Rename table 1' }));
  await user.type(await screen.findByRole('textbox', { name: 'Table name' }), '0');
  await user.click(screen.getByRole('button', { name: 'Save name' }));
  await user.click(await screen.findByRole('button', { name: 'Reload' }));

  const dialog = within(await screen.findByRole('dialog', { name: 'Rename table Patio' }));
  expect(dialog.getByLabelText('Table name')).toHaveValue('Patio');
  await user.click(dialog.getByRole('button', { name: 'Save name' }));
  await waitFor(() => expect(ifMatches).toEqual(['"1-1"', '"1-2"']));
});

test('a code is replaced once the person agrees', async () => {
  const user = userEvent.setup();
  let ifMatch: string | null = null;
  const replaced = table('1', { link: `${one.link}-new`, etag: '"1-2"' });
  serve({
    ...me,
    [`GET ${path}`]: [tables([one]), tables([replaced])],
    [`POST ${path}/${one.id}/replace-code`]: (request) => {
      ifMatch = request.headers.get('If-Match');
      return Response.json(replaced);
    },
  });
  open('/manage/tables');
  const code = async () => within(await row('1')).getByRole('img').innerHTML;
  const before = await code();

  await user.click(within(await row('1')).getByRole('button', { name: 'Replace code of table 1' }));
  const dialog = within(await screen.findByRole('dialog'));
  expect(dialog.getByText(/printed code stops working at once/)).toBeVisible();
  await user.click(dialog.getByRole('button', { name: 'Replace code' }));

  expect(
    await screen.findByText('Table 1 has a new code. Print it and put it on the table.'),
  ).toHaveFocus();
  expect(await code()).not.toBe(before);
  expect(ifMatch).toBe('"1-1"');
});

test('a table is archived once the person agrees', async () => {
  const user = userEvent.setup();
  const sent = serve({
    ...me,
    [`GET ${path}`]: [tables([one]), tables([])],
    [`DELETE ${path}/${one.id}`]: () => new Response(null, { status: 204 }),
  });
  open('/manage/tables');

  await user.click(within(await row('1')).getByRole('button', { name: 'Archive table 1' }));
  await user.click(
    within(await screen.findByRole('dialog')).getByRole('button', { name: 'Archive' }),
  );

  expect(await screen.findByText('Table 1 archived.')).toHaveFocus();
  expect(screen.queryByRole('listitem', { name: 'Table 1' })).toBeNull();
  expect(sent.filter(({ method }) => method === 'DELETE')).toHaveLength(1);
});

test('someone who cannot change tables still prints their codes', async () => {
  serve({
    ...me,
    [`GET ${path}`]: tables([one], { canChange: false, readOnlyReason: 'Only looking.' }),
  });
  open('/manage/tables');

  expect(await screen.findByText('Only looking.', {}, wait)).toBeVisible();
  const first = within(await row('1'));
  expect(first.getAllByRole('button').map((button) => button.textContent)).toEqual(['Print']);
  expect(screen.queryByLabelText('Table name')).toBeNull();
});
