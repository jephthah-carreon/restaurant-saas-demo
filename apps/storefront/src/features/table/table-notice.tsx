import { Banner } from '@demo/ui/banner';
import { Button } from '@demo/ui/button';
import { focusTitle } from '../../shared/title-focus';
import type { StorefrontMenu } from '../menu/menu-query';
import { forgetTable, type Table } from './table-store';

/** Says which table the order is for, and lets someone who isn't there order another way. */
export function TableNotice({ table, menu }: { table: Table; menu: StorefrontMenu }) {
  const leave = (
    <Button
      variant="secondary"
      onClick={() => {
        forgetTable();
        focusTitle();
      }}
    >
      I&rsquo;m not at this table
    </Button>
  );
  return menu.orderTypes.includes('dineIn') ? (
    <Banner.Info>
      <p>{`You’re ordering at table ${table.name}.`}</p>
      {leave}
    </Banner.Info>
  ) : (
    <Banner.Warning>
      <p>This store isn&rsquo;t taking orders at its tables right now.</p>
      {leave}
    </Banner.Warning>
  );
}
