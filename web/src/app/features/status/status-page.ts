import { DatePipe } from '@angular/common';
import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { components } from '../../core/api/schema';

type SystemStatus = components['schemas']['SystemStatusResponse'];

@Component({
  selector: 'app-status-page',
  imports: [DatePipe, MatButtonModule, MatCardModule, MatProgressBarModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>System status</h1>
    <mat-card appearance="outlined">
      @if (status.isLoading()) {
        <mat-progress-bar mode="indeterminate" aria-label="Checking status" />
      }
      <mat-card-content aria-live="polite">
        @if (status.error()) {
          <p role="alert">The API cannot be reached. Try again in a moment.</p>
        } @else if (status.hasValue()) {
          @let current = status.value();
          <dl>
            <dt>API</dt>
            <dd>{{ current.apiAvailable ? 'Available' : 'Unavailable' }}</dd>
            <dt>Database</dt>
            <dd>{{ current.databaseAvailable ? 'Available' : 'Unavailable' }}</dd>
            <dt>Checked</dt>
            <dd>{{ current.checkedAt | date: 'medium' }}</dd>
          </dl>
        }
      </mat-card-content>
      <mat-card-actions>
        <button matButton type="button" (click)="status.reload()">Check again</button>
      </mat-card-actions>
    </mat-card>
  `,
  styles: `
    mat-card {
      max-width: 30rem;
    }
    dl {
      display: grid;
      grid-template-columns: auto 1fr;
      gap: 0.5rem 2rem;
    }
    dd {
      margin: 0;
      font-weight: 600;
    }
  `,
})
export class StatusPage {
  protected readonly status = httpResource<SystemStatus>(() => '/api/v1/system/status');
}
