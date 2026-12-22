import { CurrencyPipe } from '@angular/common';
import { HttpClient, httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { Router, RouterLink } from '@angular/router';
import { describeError, showFieldErrors } from '../../core/api/errors';
import { Claim, Policy } from '../../core/api/models';

@Component({
  selector: 'app-claim-form-page',
  imports: [
    CurrencyPipe,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressBarModule,
    ReactiveFormsModule,
    RouterLink,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined" class="narrow">
      <h1>File a claim</h1>
      @if (policy.isLoading()) {
        <mat-progress-bar mode="indeterminate" aria-label="Loading policy" />
      }
      @if (policy.error()) {
        <p class="error" role="alert">{{ describe(policy.error()) }}</p>
      } @else if (policy.hasValue()) {
        <p class="muted">
          For policy {{ policy.value().number }}. {{ policy.value().remainingCoverage | currency }} of the coverage is
          left.
        </p>
        <form [formGroup]="form" (ngSubmit)="submit()">
          <mat-form-field appearance="outline">
            <mat-label>Amount</mat-label>
            <span matTextPrefix>$&nbsp;</span>
            <input matInput type="number" formControlName="amount" min="0.01" step="0.01" />
            <mat-error>Enter the amount of the damage.</mat-error>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>Date of the incident</mat-label>
            <input
              matInput
              type="date"
              formControlName="incidentDate"
              [min]="policy.value().startDate"
              [max]="policy.value().endDate"
            />
            <mat-error>Choose the date.</mat-error>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>What happened?</mat-label>
            <textarea matInput formControlName="description" rows="5" maxlength="2000"></textarea>
            <mat-hint>You can add photos and invoices in the next step.</mat-hint>
            <mat-error>Describe what happened.</mat-error>
          </mat-form-field>
          @if (error()) {
            <p class="error" role="alert">{{ error() }}</p>
          }
          <button matButton="filled" type="submit" [disabled]="busy()">
            {{ busy() ? 'Sending…' : 'Send claim' }}
          </button>
          <a matButton [routerLink]="['/policies', id()]">Back</a>
        </form>
      }
    </mat-card>
  `,
})
export class ClaimFormPage {
  readonly id = input.required<string>();

  protected readonly describe = describeError;
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly policy = httpResource<Policy>(() => `/api/v1/policies/${this.id()}`);
  protected readonly form = inject(NonNullableFormBuilder).group({
    amount: [null as number | null, [Validators.required, Validators.min(0.01)]],
    incidentDate: ['', Validators.required],
    description: ['', Validators.required],
  });
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  /** One key for as long as this form is open. Pressing "Send" again after a lost answer cannot file the claim twice. */
  private readonly idempotencyKey = crypto.randomUUID();

  protected submit(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.busy()) {
      return;
    }
    this.busy.set(true);
    this.error.set('');
    this.http
      .post<Claim>(`/api/v1/policies/${this.id()}/claims`, this.form.getRawValue(), {
        headers: { 'Idempotency-Key': this.idempotencyKey },
      })
      .subscribe({
        next: (claim) => void this.router.navigate(['/claims', claim.id]),
        error: (error: unknown) => {
          this.busy.set(false);
          this.error.set(describeError(error));
          showFieldErrors(this.form, error);
        },
      });
  }
}
