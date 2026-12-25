import { createFileRoute } from '@tanstack/react-router';
import { CustomerPage } from '../../features/customers/customer-page';

export const Route = createFileRoute('/_app/customers/$customerId')({
  staticData: { crumb: 'Customer' },
  component: function OneCustomer() {
    const { customerId } = Route.useParams();
    return <CustomerPage key={customerId} customerId={customerId} />;
  },
});
