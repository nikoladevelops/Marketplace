import { createFileRoute } from '@tanstack/react-router';
import { Card } from '@/components/ui';

export const Route = createFileRoute('/privacy')({ component: Privacy });

function Privacy() {
  return (
    <div className="mx-auto max-w-2xl space-y-6 py-6">
      <h1 className="text-2xl font-semibold">Privacy</h1>
      <Card className="space-y-4 text-sm leading-relaxed">
        <section className="space-y-1">
          <h2 className="font-semibold">What others can see</h2>
          <p>
            Your user name, profile picture, description, the date you joined and your ads are
            public. Your email and phone number are
            <strong> hidden by default</strong>. You can choose to show them in Settings. Even then,
            visitors who are not signed in only see a masked version (for example •••••123).
          </p>
        </section>
        <section className="space-y-1">
          <h2 className="font-semibold">Messages</h2>
          <p>
            Chats are private between you and the other person. If someone reports a chat, an
            administrator can read that conversation to review the report. Your phone number is only
            sent in a chat when you press “Share my phone number”.
          </p>
        </section>
        <section className="space-y-1">
          <h2 className="font-semibold">Photos and AI</h2>
          <p>
            Photos you upload are stored on our server. If you use “Fill in with AI”, the photos are
            sent to the AI service configured by the site operator to suggest a title, description
            and category. Nothing is published until you press “Publish ad”.
          </p>
        </section>
        <section className="space-y-1">
          <h2 className="font-semibold">In your browser</h2>
          <p>
            We use a single sign-in cookie. The list of ads you recently viewed is stored only in
            your browser and is used to recommend similar ads. Clear it any time with “Clear” on the
            homepage.
          </p>
        </section>
        <section className="space-y-1">
          <h2 className="font-semibold">Deleting your data</h2>
          <p>
            Deleting an ad removes its photos and chats. To delete your account, contact an
            administrator.
          </p>
        </section>
      </Card>
    </div>
  );
}
