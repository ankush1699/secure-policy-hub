import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, signal } from '@angular/core';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTableModule } from '@angular/material/table';
import { describeError } from '../../core/api/errors';
import { ClaimsSummaryRow } from '../../core/api/models';
import { latestValue } from '../../shared/latest-value';

@Component({
  selector: 'app-claims-report-page',
  imports: [CurrencyPipe, DecimalPipe, MatFormFieldModule, MatInputModule, MatProgressBarModule, MatTableModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Claims report</h1>
    <p class="muted">Totals of the claims submitted in this period.</p>
    <div class="filters">
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>From</mat-label>
        <input matInput type="date" [value]="from()" (change)="from.set($any($event.target).value)" />
      </mat-form-field>
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>To</mat-label>
        <input matInput type="date" [value]="to()" (change)="to.set($any($event.target).value)" />
      </mat-form-field>
    </div>
    <div class="progress">
      @if (report.isLoading()) {
        <mat-progress-bar mode="indeterminate" aria-label="Loading report" />
      }
    </div>
    @if (!period()) {
      <p class="error" role="alert">Choose a start and an end that is not before it.</p>
    } @else if (report.error()) {
      <p class="error" role="alert">{{ describe(report.error()) }}</p>
    } @else if (latest(); as rows) {
      @if (rows.length === 0) {
        <p class="empty">No claims were submitted in this period.</p>
      } @else {
        <div class="table">
          <table mat-table [dataSource]="rows">
            <ng-container matColumnDef="type">
              <th mat-header-cell *matHeaderCellDef>Policy type</th>
              <td mat-cell *matCellDef="let row">{{ row.policyType }}</td>
            </ng-container>
            <ng-container matColumnDef="claims">
              <th mat-header-cell *matHeaderCellDef>Claims</th>
              <td mat-cell *matCellDef="let row">{{ row.claims }}</td>
            </ng-container>
            <ng-container matColumnDef="undecided">
              <th mat-header-cell *matHeaderCellDef>Undecided</th>
              <td mat-cell *matCellDef="let row">{{ row.undecided }}</td>
            </ng-container>
            <ng-container matColumnDef="approved">
              <th mat-header-cell *matHeaderCellDef>Approved</th>
              <td mat-cell *matCellDef="let row">{{ row.approved }}</td>
            </ng-container>
            <ng-container matColumnDef="rejected">
              <th mat-header-cell *matHeaderCellDef>Rejected</th>
              <td mat-cell *matCellDef="let row">{{ row.rejected }}</td>
            </ng-container>
            <ng-container matColumnDef="claimedAmount">
              <th mat-header-cell *matHeaderCellDef>Claimed</th>
              <td mat-cell *matCellDef="let row">{{ row.claimedAmount | currency }}</td>
            </ng-container>
            <ng-container matColumnDef="approvedAmount">
              <th mat-header-cell *matHeaderCellDef>Approved amount</th>
              <td mat-cell *matCellDef="let row">{{ row.approvedAmount | currency }}</td>
            </ng-container>
            <ng-container matColumnDef="hours">
              <th mat-header-cell *matHeaderCellDef>Average time to decision</th>
              <td mat-cell *matCellDef="let row">
                {{ row.averageHoursToDecision === null ? 'None yet' : (row.averageHoursToDecision | number) + ' h' }}
              </td>
            </ng-container>
            <tr mat-header-row *matHeaderRowDef="columns"></tr>
            <tr mat-row *matRowDef="let row; columns: columns"></tr>
          </table>
        </div>
      }
    }
  `,
})
export class ClaimsReportPage {
  protected readonly describe = describeError;
  protected readonly columns = [
    'type',
    'claims',
    'undecided',
    'approved',
    'rejected',
    'claimedAmount',
    'approvedAmount',
    'hours',
  ];
  protected readonly to = signal(new Date().toISOString().slice(0, 10));
  protected readonly from = signal(`${this.to().slice(0, 4)}-01-01`);
  protected readonly period = computed(() => {
    const [from, to] = [this.from(), this.to()];
    return from && to && from <= to ? { from, to } : undefined;
  });
  protected readonly report = httpResource<ClaimsSummaryRow[]>(() => {
    const params = this.period();
    return params && { url: '/api/v1/reports/claims-summary', params };
  });
  protected readonly latest = latestValue(this.report);
}
