import { DatePipe } from '@angular/common';
import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatPaginatorModule } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { describeError } from '../../core/api/errors';
import { AuditOutcome, AuditPage as AuditEvents } from '../../core/api/models';
import { latestValue } from '../../shared/latest-value';
import { StatusBadge } from '../../shared/status-badge';

@Component({
  selector: 'app-audit-page',
  imports: [
    DatePipe,
    MatButtonModule,
    MatFormFieldModule,
    MatPaginatorModule,
    MatProgressBarModule,
    MatSelectModule,
    MatTableModule,
    StatusBadge,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Audit log</h1>
    <p class="muted">Who did what, and what was refused. The application cannot change or delete an entry.</p>
    <div class="filters">
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Outcome</mat-label>
        <mat-select [value]="outcome()" (selectionChange)="filterBy($event.value)">
          <mat-option [value]="null">All</mat-option>
          <mat-option value="Succeeded">Succeeded</mat-option>
          <mat-option value="Denied">Denied</mat-option>
        </mat-select>
      </mat-form-field>
    </div>
    <div class="progress">
      @if (events.isLoading()) {
        <mat-progress-bar mode="indeterminate" aria-label="Loading audit log" />
      }
    </div>
    @if (events.error()) {
      <p class="error" role="alert">{{ describe(events.error()) }}</p>
      <button matButton type="button" (click)="events.reload()">Try again</button>
    } @else if (latest(); as page) {
      @if (page.items.length === 0) {
        <p class="empty">No events yet.</p>
      } @else {
        <div class="table">
          <table mat-table [dataSource]="page.items">
            <ng-container matColumnDef="time">
              <th mat-header-cell *matHeaderCellDef>Time</th>
              <td mat-cell *matCellDef="let entry">{{ entry.occurredAt | date: 'medium' }}</td>
            </ng-container>
            <ng-container matColumnDef="user">
              <th mat-header-cell *matHeaderCellDef>User</th>
              <td mat-cell *matCellDef="let entry">{{ entry.userName ?? 'Not signed in' }}</td>
            </ng-container>
            <ng-container matColumnDef="action">
              <th mat-header-cell *matHeaderCellDef>Action</th>
              <td mat-cell *matCellDef="let entry">
                {{ entry.action }}
                @if (entry.details) {
                  <div class="muted">{{ entry.details }}</div>
                }
              </td>
            </ng-container>
            <ng-container matColumnDef="subject">
              <th mat-header-cell *matHeaderCellDef>Record</th>
              <td mat-cell *matCellDef="let entry">
                {{ entry.subjectName ?? entry.subjectType }}
                @if (entry.subjectId) {
                  <div class="id muted">{{ entry.subjectId }}</div>
                }
              </td>
            </ng-container>
            <ng-container matColumnDef="outcome">
              <th mat-header-cell *matHeaderCellDef>Outcome</th>
              <td mat-cell *matCellDef="let entry"><app-status-badge [status]="entry.outcome" /></td>
            </ng-container>
            <ng-container matColumnDef="correlation">
              <th mat-header-cell *matHeaderCellDef>Correlation ID</th>
              <td mat-cell *matCellDef="let entry">
                <span class="id">{{ entry.correlationId }}</span>
              </td>
            </ng-container>
            <tr mat-header-row *matHeaderRowDef="columns"></tr>
            <tr mat-row *matRowDef="let row; columns: columns"></tr>
          </table>
        </div>
        <mat-paginator
          aria-label="Pages of the audit log"
          [length]="page.totalCount"
          [pageIndex]="pageNumber() - 1"
          [pageSize]="pageSize"
          [hidePageSize]="true"
          (page)="pageNumber.set($event.pageIndex + 1)"
        />
      }
    }
  `,
  styles: `
    td {
      min-width: 8rem;
      overflow-wrap: anywhere;
    }
    .id {
      font-family: ui-monospace, monospace;
      font-size: 0.75rem;
    }
  `,
})
export class AuditPage {
  protected readonly describe = describeError;
  protected readonly columns = ['time', 'user', 'action', 'subject', 'outcome', 'correlation'];
  protected readonly pageSize = 20;
  protected readonly pageNumber = signal(1);
  protected readonly outcome = signal<AuditOutcome | null>(null);
  protected readonly events = httpResource<AuditEvents>(() => {
    const outcome = this.outcome();
    return {
      url: '/api/v1/admin/audit-events',
      params: { ...(outcome ? { outcome } : {}), page: this.pageNumber(), pageSize: this.pageSize },
    };
  });
  protected readonly latest = latestValue(this.events);

  protected filterBy(outcome: AuditOutcome | null): void {
    this.outcome.set(outcome);
    this.pageNumber.set(1);
  }
}
