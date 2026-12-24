import { Link } from '@tanstack/react-router';
import { StorePage } from '../../shared/store-page';
import { LiveBoard } from './live-board';
import { kitchenQuery } from './orders-query';

export function LiveBoardPage() {
  return (
    <StorePage
      heading="Orders"
      prompt="Choose the store whose orders you want to see."
      query={kitchenQuery}
      className="max-w-screen-2xl"
    >
      {(kitchen) => (
        <>
          <Link to="/orders/all" className="self-start text-sm underline">
            All orders
          </Link>
          <LiveBoard kitchen={kitchen} />
        </>
      )}
    </StorePage>
  );
}
