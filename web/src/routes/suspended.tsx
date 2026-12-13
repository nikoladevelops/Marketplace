import { Link, createFileRoute } from '@tanstack/react-router';
import { Card } from '@/components/ui';

export const Route = createFileRoute('/suspended')({
  component: () => (
    <div className="mx-auto max-w-lg py-16">
      <Card className="space-y-3 p-8 text-center">
        <h1 className="text-2xl font-semibold">Account suspended</h1>
        <p className="text-muted">
          An administrator has suspended this account. Your ads are hidden and you have been signed
          out. Contact support if you believe this is a mistake.
        </p>
        <Link to="/" className="inline-block pt-2 font-medium text-brand-700 hover:underline">
          Back to the homepage
        </Link>
      </Card>
    </div>
  ),
});
