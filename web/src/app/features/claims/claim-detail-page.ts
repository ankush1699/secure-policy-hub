import { CurrencyPipe, DOCUMENT, DatePipe } from '@angular/common';
import { HttpClient, httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { describeError } from '../../core/api/errors';
import { Claim, ClaimAction, ClaimDocument } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { StatusBadge } from '../../shared/status-badge';

const MAX_BYTES = 5 * 1024 * 1024;

@Component({
  selector: 'app-claim-detail-page',
  imports: [
    CurrencyPipe,
    DatePipe,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressBarModule,
    ReactiveFormsModule,
    RouterLink,
    StatusBadge,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <p><a routerLink="/claims">All claims</a></p>
    @if (claim.isLoading()) {
      <mat-progress-bar mode="indeterminate" aria-label="Loading claim" />
    }
    @if (claim.error()) {
      <h1>Claim</h1>
      <p class="error" role="alert">{{ describe(claim.error()) }}</p>
    } @else if (claim.hasValue()) {
      @let current = claim.value();
      <header class="page-header">
        <h1>{{ current.number }}</h1>
        <app-status-badge [status]="current.status" />
      </header>
      @if (problem()) {
        <p class="error" role="alert">{{ problem() }}</p>
      }
      <div class="sections">
        <mat-card appearance="outlined">
          <mat-card-content>
            <dl class="facts">
              <dt>Customer</dt>
              <dd>{{ current.customerName }}</dd>
              <dt>Policy</dt>
              <dd>{{ current.policyNumber }}</dd>
              <dt>Amount</dt>
              <dd>{{ current.amount | currency }}</dd>
              <dt>Incident</dt>
              <dd>{{ current.incidentDate | date }}</dd>
            </dl>
            <h2 class="spaced">What happened</h2>
            <p class="description">{{ current.description }}</p>
          </mat-card-content>
          @if (can('Review') || can('Pay') || (can('Approve') && !rejecting())) {
            <mat-card-actions>
              @if (can('Review')) {
                <button matButton="filled" type="button" [disabled]="busy()" (click)="decide('review')">
                  Start review
                </button>
              }
              @if (can('Approve')) {
                <button matButton="filled" type="button" [disabled]="busy()" (click)="decide('approve')">
                  {{ current.decisions.length ? 'Approve as second person' : 'Approve' }}
                </button>
                <button matButton="outlined" type="button" (click)="rejecting.set(true)">Reject</button>
              }
              @if (can('Pay')) {
                <button matButton="filled" type="button" [disabled]="busy()" (click)="decide('pay')">
                  Mark as paid
                </button>
              }
            </mat-card-actions>
          }
          @if (can('Reject') && rejecting()) {
            <form class="reject" (submit)="$event.preventDefault(); reject()">
              <mat-form-field appearance="outline">
                <mat-label>Reason, shown to the customer</mat-label>
                <textarea matInput [formControl]="reason" rows="3" maxlength="500"></textarea>
                <mat-error>Give a reason.</mat-error>
              </mat-form-field>
              <div>
                <button matButton="filled" type="submit" [disabled]="busy()">Reject claim</button>
                <button matButton type="button" (click)="rejecting.set(false)">Back</button>
              </div>
            </form>
          }
        </mat-card>

        <mat-card appearance="outlined">
          <mat-card-content>
            <h2>History</h2>
            <ol class="history">
              <li>
                Submitted <span class="muted">{{ current.submittedAt | date: 'medium' }}</span>
              </li>
              @for (decision of current.decisions; track decision.decidedAt) {
                <li>
                  {{ decision.decision }}
                  @if (decision.adjusterName) {
                    by {{ decision.adjusterName }}
                  }
                  <span class="muted">{{ decision.decidedAt | date: 'medium' }}</span>
                  @if (decision.reason) {
                    <p class="description">{{ decision.reason }}</p>
                  }
                </li>
              }
              @if (current.status === 'UnderReview') {
                <li>
                  {{ current.decisions.length ? 'Waiting for a second approval' : 'Under review' }}
                </li>
              }
              @if (current.paidAt) {
                <li>
                  Paid <span class="muted">{{ current.paidAt | date: 'medium' }}</span>
                </li>
              }
            </ol>
            @if (isAdjuster() && current.needsTwoApprovals) {
              <p class="muted">Above {{ 10000 | currency }}, two different adjusters have to approve.</p>
            }
          </mat-card-content>
        </mat-card>

        <mat-card appearance="outlined">
          <mat-card-content>
            <h2>Documents</h2>
            <ul class="documents">
              @for (document of current.documents; track document.id) {
                <li>
                  <button matButton type="button" (click)="download(document)">{{ document.fileName }}</button>
                  <span class="muted">{{ size(document) }}</span>
                </li>
              } @empty {
                <li class="muted">No documents yet.</li>
              }
            </ul>
            @if (canUpload()) {
              <input
                #file
                class="file"
                id="file"
                type="file"
                accept=".pdf,.png,.jpg,.jpeg"
                [disabled]="busy()"
                (change)="upload(file)"
              />
              <label for="file" class="muted">Add a document: PDF, PNG or JPEG, up to 5 MB.</label>
            }
          </mat-card-content>
        </mat-card>
      </div>
    }
  `,
  styles: `
    .sections {
      display: grid;
      gap: 1rem;
    }
    .spaced {
      margin-top: 1.5rem;
    }
    .description {
      white-space: pre-wrap;
      overflow-wrap: anywhere;
    }
    .history {
      padding-left: 1.25rem;
      line-height: 2;
    }
    .documents {
      list-style: none;
      padding: 0;
    }
    .reject {
      display: grid;
      gap: 0.5rem;
      padding: 1rem;
    }
    .file {
      display: block;
      max-width: 100%;
      margin-bottom: 0.5rem;
    }
  `,
})
export class ClaimDetailPage {
  readonly id = input.required<string>();

  protected readonly describe = describeError;
  protected readonly busy = signal(false);
  protected readonly problem = signal('');
  protected readonly rejecting = signal(false);
  protected readonly reason = new FormControl('', { nonNullable: true, validators: Validators.required });
  protected readonly claim = httpResource<Claim>(() => `/api/v1/claims/${this.id()}`);
  private readonly user = inject(AuthService).user;
  protected readonly isAdjuster = computed(() => this.user()?.role === 'Adjuster');
  protected readonly canUpload = computed(
    () =>
      this.user()?.role === 'Customer' &&
      this.claim.hasValue() &&
      ['Submitted', 'UnderReview'].includes(this.claim.value().status),
  );
  private readonly http = inject(HttpClient);
  private readonly document = inject(DOCUMENT);

  /** The API lists what this user can do next, so the rules are not repeated here. */
  protected can(action: ClaimAction): boolean {
    return this.claim.hasValue() && this.claim.value().actions.includes(action);
  }

  protected decide(step: 'review' | 'approve' | 'pay'): void {
    const version = this.claim.value()?.version;
    this.run(this.http.post<Claim>(`/api/v1/claims/${this.id()}/${step}`, { version }));
  }

  protected reject(): void {
    this.reason.markAsTouched();
    if (this.reason.valid) {
      const body = { version: this.claim.value()?.version, reason: this.reason.value };
      this.run(this.http.post<Claim>(`/api/v1/claims/${this.id()}/reject`, body));
    }
  }

  protected upload(input: HTMLInputElement): void {
    const file = input.files?.[0];
    if (!file) {
      return;
    }
    if (file.size > MAX_BYTES) {
      this.problem.set('A document can be at most 5 MB.');
      input.value = '';
      return;
    }
    const form = new FormData();
    form.append('file', file);
    this.run(this.http.post<Claim>(`/api/v1/claims/${this.id()}/documents`, form), () => (input.value = ''));
  }

  /** A plain link would not carry the access token, so the file is fetched first. */
  protected download(file: ClaimDocument): void {
    this.http.get(`/api/v1/claims/${this.id()}/documents/${file.id}`, { responseType: 'blob' }).subscribe({
      next: (content) => {
        const link = this.document.createElement('a');
        link.href = URL.createObjectURL(content);
        link.download = file.fileName;
        link.click();
        URL.revokeObjectURL(link.href);
      },
      error: (error: unknown) => this.problem.set(describeError(error)),
    });
  }

  protected size(file: ClaimDocument): string {
    return file.size < 1024 * 1024
      ? `${Math.ceil(file.size / 1024)} KB`
      : `${(file.size / 1024 / 1024).toFixed(1)} MB`;
  }

  private run(request: Observable<Claim>, done?: () => void): void {
    this.busy.set(true);
    this.problem.set('');
    request
      .subscribe({
        next: (changed) => {
          this.rejecting.set(false);
          this.claim.set(changed);
        },
        error: (error: unknown) => this.problem.set(describeError(error)),
      })
      .add(() => {
        this.busy.set(false);
        done?.();
      });
  }
}
