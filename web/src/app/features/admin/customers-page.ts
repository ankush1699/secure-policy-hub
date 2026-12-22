import { HttpClient, httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatPaginatorModule } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { describeError } from '../../core/api/errors';
import { CustomerAssignment, CustomerAssignmentPage, UserPage } from '../../core/api/models';
import { latestValue } from '../../shared/latest-value';

@Component({
  selector: 'app-customers-page',
  imports: [MatFormFieldModule, MatPaginatorModule, MatProgressBarModule, MatSelectModule, MatTableModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Customers</h1>
    <p class="muted">An agent can only see and change the policies of the customers assigned to them.</p>
    <p class="notice" aria-live="polite">{{ notice() }}</p>
    <div class="progress">
      @if (customers.isLoading()) {
        <mat-progress-bar mode="indeterminate" aria-label="Loading customers" />
      }
    </div>
    @if (customers.error() ?? agents.error(); as error) {
      <p class="error" role="alert">{{ describe(error) }}</p>
    } @else if (latest(); as current) {
      @if (current.items.length === 0) {
        <p class="empty">Nobody has registered yet.</p>
      } @else {
        @if (agents.hasValue() && agents.value().items.length === 0) {
          <p class="empty">There are no agents yet. Give a user the role Agent first.</p>
        }
        <div class="table">
          <table mat-table [dataSource]="current.items">
            <ng-container matColumnDef="name">
              <th mat-header-cell *matHeaderCellDef>Name</th>
              <td mat-cell *matCellDef="let customer">{{ customer.name }}</td>
            </ng-container>
            <ng-container matColumnDef="email">
              <th mat-header-cell *matHeaderCellDef>Email</th>
              <td mat-cell *matCellDef="let customer">{{ customer.email }}</td>
            </ng-container>
            <ng-container matColumnDef="agent">
              <th mat-header-cell *matHeaderCellDef>Agent</th>
              <td mat-cell *matCellDef="let customer">
                <mat-form-field appearance="outline" subscriptSizing="dynamic">
                  <mat-select
                    placeholder="Not assigned"
                    [aria-label]="'Agent of ' + customer.name"
                    [value]="customer.agentId"
                    (selectionChange)="assign(customer, $event.value)"
                  >
                    @for (agent of agents.value()?.items; track agent.id) {
                      <mat-option [value]="agent.id">{{ agent.fullName }}</mat-option>
                    }
                  </mat-select>
                </mat-form-field>
              </td>
            </ng-container>
            <tr mat-header-row *matHeaderRowDef="columns"></tr>
            <tr mat-row *matRowDef="let row; columns: columns"></tr>
          </table>
        </div>
        <mat-paginator
          aria-label="Pages of customers"
          [length]="current.totalCount"
          [pageIndex]="page() - 1"
          [pageSize]="pageSize"
          [hidePageSize]="true"
          (page)="page.set($event.pageIndex + 1)"
        />
      }
    }
  `,
})
export class CustomersPage {
  protected readonly describe = describeError;
  protected readonly columns = ['name', 'email', 'agent'];
  protected readonly pageSize = 20;
  protected readonly page = signal(1);
  protected readonly notice = signal('');
  protected readonly customers = httpResource<CustomerAssignmentPage>(() => ({
    url: '/api/v1/admin/customers',
    params: { page: this.page(), pageSize: this.pageSize },
  }));
  protected readonly latest = latestValue(this.customers);
  protected readonly agents = httpResource<UserPage>(() => '/api/v1/admin/users?role=Agent&pageSize=100');
  private readonly http = inject(HttpClient);

  protected assign(customer: CustomerAssignment, agentId: string): void {
    this.http.put(`/api/v1/admin/customers/${customer.id}/agent`, { agentId }).subscribe({
      next: () => this.notice.set(`Saved the agent of ${customer.name}.`),
      error: (error: unknown) => this.notice.set(describeError(error)),
      complete: () => this.customers.reload(),
    });
  }
}
