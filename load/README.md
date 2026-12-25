# load

A [k6](https://k6.io) load test of the reports, on the restaurant with a million orders. It reads the dashboard, sales by day, products and taxes as many visitors at once, each for days of their own. It refuses any address that isn't on this computer, so never point it at the live demo.

1. Start the stack with the performance restaurant, from the repository root, with `MSSQL_PID=Express` in `.env` as in production (it takes a while the first time, see [db/README.md](../db/README.md)):

   ```sh
   docker compose --profile performance -f docker-compose.yml -f load/docker-compose.load.yml up -d
   ```

2. Run it, with [k6 installed](https://grafana.com/docs/k6/latest/set-up/install-k6/):

   ```sh
   k6 run load/reports.js
   ```

   `-e VISITORS=10` and `-e DURATION=3m` are the defaults.

3. For the numbers without the summary tables, start the API again reading everything from the orders, and run it once more:

   ```sh
   REPORTS_READ_LIVE=true docker compose --profile performance -f docker-compose.yml -f load/docker-compose.load.yml up -d api
   ```

4. Afterwards, put the API back as it was:

   ```sh
   docker compose --profile performance up -d api
   ```

The results are in [docs/benchmarks.md](../docs/benchmarks.md).
