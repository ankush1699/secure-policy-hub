import { HttpClient, httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import {
  AbstractControl,
  NonNullableFormBuilder,
  ReactiveFormsModule,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { Router, RouterLink } from '@angular/router';
import { describeError, showFieldErrors } from '../../core/api/errors';
import { Customer, POLICY_TYPES, Policy, PolicyType } from '../../core/api/models';

/** Puts the error on the end date, where it is shown. */
function endsAfterStart(end: AbstractControl<string>): ValidationErrors | null {
  const start = end.parent?.get('startDate')?.value as string | undefined;
  return start && end.value && end.value <= start ? { order: true } : null;
}

@Component({
  selector: 'app-policy-form-page',
  imports: [
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressBarModule,
    MatSelectModule,
    ReactiveFormsModule,
    RouterLink,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-card appearance="outlined" class="narrow">
      <h1>{{ id() ? 'Edit draft' : 'New policy' }}</h1>
      @if (customers.isLoading() || policy.isLoading()) {
        <mat-progress-bar mode="indeterminate" aria-label="Loading form" />
      }
      @if (customers.error() ?? policy.error(); as loadError) {
        <p class="error" role="alert">{{ describe(loadError) }}</p>
      } @else if (!id() && customers.hasValue() && customers.value().length === 0) {
        <p class="empty">No customer is assigned to you yet. An administrator can do that.</p>
      } @else {
        <form [formGroup]="form" (ngSubmit)="submit()">
          @if (!id()) {
            <mat-form-field appearance="outline">
              <mat-label>Customer</mat-label>
              <mat-select formControlName="customerId">
                @for (customer of customers.value(); track customer.id) {
                  <mat-option [value]="customer.id">{{ customer.name }}</mat-option>
                }
              </mat-select>
              <mat-error>Choose a customer.</mat-error>
            </mat-form-field>
          }
          <mat-form-field appearance="outline">
            <mat-label>Type</mat-label>
            <mat-select formControlName="type">
              @for (type of types; track type) {
                <mat-option [value]="type">{{ type }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>Premium</mat-label>
            <span matTextPrefix>$&nbsp;</span>
            <input matInput type="number" formControlName="premium" min="0.01" step="0.01" />
            <mat-error>Enter an amount from 0.01 to 1,000,000.</mat-error>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>Coverage</mat-label>
            <span matTextPrefix>$&nbsp;</span>
            <input matInput type="number" formControlName="coverageLimit" min="0.01" step="0.01" />
            <mat-error>Enter an amount from 0.01 to 100,000,000.</mat-error>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>Start date</mat-label>
            <input matInput type="date" formControlName="startDate" />
            <mat-error>Choose a start date.</mat-error>
          </mat-form-field>
          <mat-form-field appearance="outline">
            <mat-label>End date</mat-label>
            <input matInput type="date" formControlName="endDate" />
            <mat-error>The end date must be after the start date.</mat-error>
          </mat-form-field>
          @if (error()) {
            <p class="error" role="alert">{{ error() }}</p>
          }
          <button matButton="filled" type="submit" [disabled]="busy()">
            {{ busy() ? 'Saving…' : 'Save draft' }}
          </button>
          <a matButton [routerLink]="id() ? ['/policies', id()] : '/policies'">Back</a>
        </form>
      }
    </mat-card>
  `,
})
export class PolicyFormPage {
  /** Set when editing an existing draft. */
  readonly id = input<string>();

  protected readonly describe = describeError;
  protected readonly types = POLICY_TYPES;
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly customers = httpResource<Customer[]>(() => (this.id() ? undefined : '/api/v1/customers'));
  protected readonly policy = httpResource<Policy>(() => (this.id() ? `/api/v1/policies/${this.id()}` : undefined));

  private readonly fields = inject(NonNullableFormBuilder);
  protected readonly form = this.fields.group({
    customerId: ['', Validators.required],
    type: this.fields.control<PolicyType>('Home', Validators.required),
    premium: this.fields.control<number | null>(null, [
      Validators.required,
      Validators.min(0.01),
      Validators.max(1_000_000),
    ]),
    coverageLimit: this.fields.control<number | null>(null, [
      Validators.required,
      Validators.min(0.01),
      Validators.max(100_000_000),
    ]),
    startDate: ['', Validators.required],
    endDate: ['', [Validators.required, endsAfterStart]],
  });
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  constructor() {
    effect(() => {
      if (this.policy.hasValue()) {
        this.form.patchValue(this.policy.value());
      }
    });
    this.form.controls.startDate.valueChanges.subscribe(() => this.form.controls.endDate.updateValueAndValidity());
  }

  protected submit(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.busy()) {
      return;
    }
    this.busy.set(true);
    this.error.set('');
    const { customerId, ...terms } = this.form.getRawValue();
    const id = this.id();
    const request = id
      ? this.http.put<Policy>(`/api/v1/policies/${id}`, { ...terms, version: this.policy.value()?.version })
      : this.http.post<Policy>('/api/v1/policies', { ...terms, customerId });
    request.subscribe({
      next: (policy) => void this.router.navigate(['/policies', policy.id]),
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(describeError(error));
        showFieldErrors(this.form, error);
      },
    });
  }
}
