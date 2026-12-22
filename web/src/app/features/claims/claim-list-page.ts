import { CurrencyPipe, DatePipe } from '@angular/common';
import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatPaginatorModule } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { describeError } from '../../core/api/errors';
import { CLAIM_STATUSES, Claim, ClaimPage, ClaimStatus } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { latestValue } from '../../shared/latest-value';
import { StatusBadge, statusLabel } from '../../shared/status-badge';

@Component({
  selector: 'app-claim-list-page',
  imports: [
    CurrencyPipe,
    DatePipe,
    MatButtonModule,
    MatFormFieldModule,
    MatPaginatorModule,
    MatProgressBarModule,
    MatSelectModule,
    MatTableModule,
    RouterLink,
    StatusBadge,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Claims</h1>
    @if (isAdjuster()) {
      <p class="muted">New claims, the ones you are reviewing, and those waiting for a second approval.</p>
    }
    <div class="filters">
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Status</mat-label>
        <mat-select [value]="status()" (selectionChange)="filterBy($event.value)">
          <mat-option [value]="null">All</mat-option>
          @for (option of statuses; track option) {
            <mat-option [value]="option">{{ label(option) }}</mat-option>
          }
        </mat-select>
      </mat-form-field>
    </div>
    <div class="progress">
      @if (claims.isLoading()) {
        <mat-progress-bar mode="indeterminate" aria-label="Loading claims" />
      }
    </div>
    @if (claims.error()) {
      <p class="error" role="alert">{{ describe(claims.error()) }}</p>
      <button matButton type="button" (click)="claims.reload()">Try again</button>
    } @else if (latest(); as page) {
      @if (page.items.length === 0) {
        <p class="empty">
          @if (status()) {
            No claim has this status.
          } @else if (isAdjuster()) {
            Nothing to review right now.
          } @else {
            You have no claims. To file one, open the policy it belongs to.
          }
        </p>
      } @else {
        <div class="table">
          <table mat-table [dataSource]="page.items">
            <ng-container matColumnDef="number">
              <th mat-header-cell *matHeaderCellDef>Number</th>
              <td mat-cell *matCellDef="let claim">
                <a [routerLink]="['/claims', claim.id]">{{ claim.number }}</a>
              </td>
            </ng-container>
            <ng-container matColumnDef="customer">
              <th mat-header-cell *matHeaderCellDef>Customer</th>
              <td mat-cell *matCellDef="let claim">{{ claim.customerName }}</td>
            </ng-container>
            <ng-container matColumnDef="status">
              <th mat-header-cell *matHeaderCellDef>Status</th>
              <td mat-cell *matCellDef="let claim">
                <app-status-badge [status]="claim.status" />
                @if (waitsForSecond(claim)) {
                  <span class="muted"> needs a second approval</span>
                }
              </td>
            </ng-container>
            <ng-container matColumnDef="amount">
              <th mat-header-cell *matHeaderCellDef>Amount</th>
              <td mat-cell *matCellDef="let claim">{{ claim.amount | currency }}</td>
            </ng-container>
            <ng-container matColumnDef="submitted">
              <th mat-header-cell *matHeaderCellDef>Submitted</th>
              <td mat-cell *matCellDef="let claim">{{ claim.submittedAt | date }}</td>
            </ng-container>
            <tr mat-header-row *matHeaderRowDef="columns()"></tr>
            <tr mat-row *matRowDef="let row; columns: columns()"></tr>
          </table>
        </div>
        <mat-paginator
          aria-label="Pages of claims"
          [length]="page.totalCount"
          [pageIndex]="pageNumber() - 1"
          [pageSize]="pageSize"
          [hidePageSize]="true"
          (page)="pageNumber.set($event.pageIndex + 1)"
        />
      }
    }
  `,
})
export class ClaimListPage {
  protected readonly describe = describeError;
  protected readonly label = statusLabel;
  protected readonly statuses = CLAIM_STATUSES;
  protected readonly pageSize = 20;
  protected readonly pageNumber = signal(1);
  protected readonly status = signal<ClaimStatus | null>(null);
  private readonly user = inject(AuthService).user;
  protected readonly isAdjuster = computed(() => this.user()?.role === 'Adjuster');
  protected readonly columns = computed(() =>
    this.isAdjuster()
      ? ['number', 'customer', 'status', 'amount', 'submitted']
      : ['number', 'status', 'amount', 'submitted'],
  );
  protected readonly claims = httpResource<ClaimPage>(() => {
    const status = this.status();
    return {
      url: '/api/v1/claims',
      params: { ...(status ? { status } : {}), page: this.pageNumber(), pageSize: this.pageSize },
    };
  });
  protected readonly latest = latestValue(this.claims);

  protected filterBy(status: ClaimStatus | null): void {
    this.status.set(status);
    this.pageNumber.set(1);
  }

  protected waitsForSecond(claim: Claim): boolean {
    return claim.status === 'UnderReview' && claim.decisions.length > 0;
  }
}
