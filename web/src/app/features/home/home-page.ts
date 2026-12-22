import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { RouterLink } from '@angular/router';
import { Role } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';

interface Task {
  title: string;
  text: string;
  link: string;
  roles: readonly Role[];
}

const TASKS: readonly Task[] = [
  {
    title: 'Policies',
    text: 'See your policies and what they cover.',
    link: '/policies',
    roles: ['Customer'],
  },
  {
    title: 'Policies',
    text: 'Quote, activate and cancel policies for your customers.',
    link: '/policies',
    roles: ['Agent'],
  },
  {
    title: 'Claims',
    text: 'Follow your claims and add documents.',
    link: '/claims',
    roles: ['Customer'],
  },
  {
    title: 'Claims',
    text: 'Review new claims and decide on them.',
    link: '/claims',
    roles: ['Adjuster'],
  },
  {
    title: 'Customers',
    text: 'Choose which agent looks after which customer.',
    link: '/admin/customers',
    roles: ['Admin'],
  },
  { title: 'Users', text: 'See all accounts and change roles.', link: '/admin/users', roles: ['Admin'] },
  {
    title: 'Audit log',
    text: 'See who did what, and what was refused.',
    link: '/admin/audit',
    roles: ['Admin'],
  },
  {
    title: 'Claims report',
    text: 'Totals per policy type for any period.',
    link: '/admin/claims-report',
    roles: ['Admin'],
  },
  {
    title: 'Sign-in security',
    text: 'Protect your account with an authenticator app.',
    link: '/security',
    roles: ['Customer', 'Agent', 'Adjuster', 'Admin'],
  },
  {
    title: 'System status',
    text: 'Check that the API and the database respond.',
    link: '/status',
    roles: ['Customer', 'Agent', 'Adjuster', 'Admin'],
  },
];

@Component({
  selector: 'app-home-page',
  imports: [MatButtonModule, MatCardModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Welcome, {{ user()?.fullName }}</h1>
    <p class="muted">You are signed in as {{ user()?.email }}. Role: {{ user()?.role }}.</p>
    @if (user()?.role === 'Admin' && !mfaEnabled()) {
      <p class="notice" role="status">
        Administrators need two-step sign-in. <a routerLink="/security">Set it up</a> to open the administration pages.
      </p>
    }
    <div class="cards">
      @for (task of tasks(); track task.link) {
        <mat-card appearance="outlined">
          <mat-card-content>
            <h2>{{ task.title }}</h2>
            <p>{{ task.text }}</p>
          </mat-card-content>
          <mat-card-actions>
            <a matButton [routerLink]="task.link">Open {{ task.title.toLowerCase() }}</a>
          </mat-card-actions>
        </mat-card>
      }
    </div>
  `,
  styles: `
    .cards {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(16rem, 1fr));
      gap: 1rem;
      margin-top: 2rem;
    }
  `,
})
export class HomePage {
  private readonly auth = inject(AuthService);
  protected readonly user = this.auth.user;
  protected readonly mfaEnabled = this.auth.mfaEnabled;
  protected readonly tasks = computed(() => TASKS.filter((task) => task.roles.includes(this.user()?.role as Role)));
}
