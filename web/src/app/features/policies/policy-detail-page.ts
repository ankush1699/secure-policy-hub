import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { describeError } from '../../core/api/errors';
import { Policy, PolicyStatus } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { StatusBadge } from '../../shared/status-badge';

type Step = 'quote' | 'activate' | 'cancel';

const NEXT_STEPS: Partial<Record<PolicyStatus, { step: Step; label: string }>> = {
  Draft: { step: 'quote', label: 'Send quote' },
  Quoted: { step: 'activate', label: 'Activate' },
  Active: { step: 'cancel', label: 'Cancel policy' },
};

@Component({
  selector: 'app-policy-detail-page',
  imports: [CurrencyPipe, DatePipe, MatButtonModule, MatCardModule, MatProgressBarModule, RouterLink, StatusBadge],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p><a routerLink="/policies">All policies</a></p>
    @if (policy.isLoading()) {
      <mat-progress-bar mode="indeterminate" aria-label="Loading policy" />
    }
    @if (policy.error()) {
      <h1>Policy</h1>
      <p class="error" role="alert">{{ describe(policy.error()) }}</p>
    } @else if (policy.hasValue()) {
      @let current = policy.value();
      <header class="page-header">
        <h1>{{ current.number }}</h1>
        <app-status-badge [status]="current.status" />
      </header>
      <mat-card appearance="outlined">
        <mat-card-content>
          <dl class="facts">
            <dt>Customer</dt>
            <dd>{{ current.customerName }}</dd>
            <dt>Type</dt>
            <dd>{{ current.type }}</dd>
            <dt>Premium</dt>
            <dd>{{ current.premium | currency }}</dd>
            <dt>Coverage</dt>
            <dd>{{ current.coverageLimit | currency }} ({{ current.remainingCoverage | currency }} left)</dd>
            <dt>Period</dt>
            <dd>{{ current.startDate | date }} to {{ current.endDate | date }}</dd>
          </dl>
          @if (problem()) {
            <p class="error" role="alert">{{ problem() }}</p>
          }
        </mat-card-content>
        @if (isAgent() && nextStep(); as next) {
          <mat-card-actions>
            <button
              [matButton]="next.step === 'cancel' ? 'outlined' : 'filled'"
              type="button"
              [disabled]="busy()"
              (click)="take(next.step, current)"
            >
              {{ next.step === 'cancel' && confirming() ? 'Yes, cancel this policy' : next.label }}
            </button>
            @if (confirming()) {
              <button matButton type="button" (click)="confirming.set(false)">Keep it</button>
            }
            @if (current.status === 'Draft') {
              <a matButton [routerLink]="['/policies', current.id, 'edit']">Edit</a>
            }
          </mat-card-actions>
        } @else if (canClaim()) {
          <mat-card-actions>
            <a matButton="filled" [routerLink]="['/policies', current.id, 'claim']">File a claim</a>
          </mat-card-actions>
        }
      </mat-card>
    }
  `,
})
export class PolicyDetailPage {
  readonly id = input.required<string>();

  protected readonly describe = describeError;
  protected readonly busy = signal(false);
  protected readonly problem = signal('');
  protected readonly confirming = signal(false);
  protected readonly policy = httpResource<Policy>(() => `/api/v1/policies/${this.id()}`);
  protected readonly nextStep = computed(() =>
    this.policy.hasValue() ? NEXT_STEPS[this.policy.value().status] : undefined,
  );
  private readonly user = inject(AuthService).user;
  protected readonly isAgent = computed(() => this.user()?.role === 'Agent');
  protected readonly canClaim = computed(
    () =>
      this.user()?.role === 'Customer' &&
      this.policy.hasValue() &&
      ['Active', 'Expired'].includes(this.policy.value().status),
  );
  private readonly http = inject(HttpClient);

  protected take(step: Step, policy: Policy): void {
    if (step === 'cancel' && !this.confirming()) {
      this.confirming.set(true);
      return;
    }
    this.confirming.set(false);
    this.busy.set(true);
    this.problem.set('');
    this.http.post<Policy>(`/api/v1/policies/${policy.id}/${step}`, { version: policy.version }).subscribe({
      next: (changed) => {
        this.busy.set(false);
        this.policy.set(changed);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.problem.set(describeError(error));
      },
    });
  }
}
