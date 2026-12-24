import { createFileRoute } from '@tanstack/react-router';
import { LiveBoardPage } from '../../features/orders/live-board-page';

export const Route = createFileRoute('/_app/orders/')({ component: LiveBoardPage });
