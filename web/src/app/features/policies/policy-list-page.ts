import { CurrencyPipe, DatePipe } from '@angular/common';
import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatSortModule, Sort } from '@angular/material/sort';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { debounceTime, distinctUntilChanged, tap } from 'rxjs';
import { describeError } from '../../core/api/errors';
import { POLICY_STATUSES, PolicyPage, PolicySort, PolicyStatus } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { latestValue } from '../../shared/latest-value';
import { StatusBadge } from '../../shared/status-badge';

@Component({
  selector: 'app-policy-list-page',
  imports: [
    CurrencyPipe,
    DatePipe,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatPaginatorModule,
    MatProgressBarModule,
    MatSelectModule,
    MatSortModule,
    MatTableModule,
    ReactiveFormsModule,
    RouterLink,
    StatusBadge,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <header class="page-header">
      <h1>Policies</h1>
      @if (isAgent()) {
        <a matButton="filled" routerLink="/policies/new">New policy</a>
      }
    </header>
    <div class="filters">
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>{{ isAgent() ? 'Search by number or customer' : 'Search by number' }}</mat-label>
        <input matInput type="search" [formControl]="search" maxlength="50" />
      </mat-form-field>
      <mat-form-field appearance="outline" subscriptSizing="dynamic">
        <mat-label>Status</mat-label>
        <mat-select [value]="status()" (selectionChange)="filterBy($event.value)">
          <mat-option [value]="null">All</mat-option>
          @for (option of statuses(); track option) {
            <mat-option [value]="option">{{ option }}</mat-option>
          }
        </mat-select>
      </mat-form-field>
    </div>
    <div class="progress">
      @if (policies.isLoading()) {
        <mat-progress-bar mode="indeterminate" aria-label="Loading policies" />
      }
    </div>
    @if (policies.error()) {
      <p class="error" role="alert">{{ describe(policies.error()) }}</p>
      <button matButton type="button" (click)="policies.reload()">Try again</button>
    } @else if (latest(); as page) {
      @if (page.items.length === 0) {
        <p class="empty">
          @if (isFiltered()) {
            No policy matches these filters.
          } @else if (isAgent()) {
            No policies yet. Create the first one for a customer.
          } @else {
            You have no policies yet. Your agent will add them here.
          }
        </p>
      } @else {
        <div class="table">
          <table
            mat-table
            matSort
            matSortActive="CreatedAt"
            matSortDirection="desc"
            [dataSource]="page.items"
            (matSortChange)="sortBy($event)"
          >
            <ng-container matColumnDef="number">
              <th mat-header-cell *matHeaderCellDef mat-sort-header="Number">Number</th>
              <td mat-cell *matCellDef="let policy">
                <a [routerLink]="['/policies', policy.id]">{{ policy.number }}</a>
              </td>
            </ng-container>
            <ng-container matColumnDef="customer">
              <th mat-header-cell *matHeaderCellDef>Customer</th>
              <td mat-cell *matCellDef="let policy">{{ policy.customerName }}</td>
            </ng-container>
            <ng-container matColumnDef="type">
              <th mat-header-cell *matHeaderCellDef>Type</th>
              <td mat-cell *matCellDef="let policy">{{ policy.type }}</td>
            </ng-container>
            <ng-container matColumnDef="status">
              <th mat-header-cell *matHeaderCellDef>Status</th>
              <td mat-cell *matCellDef="let policy"><app-status-badge [status]="policy.status" /></td>
            </ng-container>
            <ng-container matColumnDef="premium">
              <th mat-header-cell *matHeaderCellDef mat-sort-header="Premium">Premium</th>
              <td mat-cell *matCellDef="let policy">{{ policy.premium | currency }}</td>
            </ng-container>
            <ng-container matColumnDef="ends">
              <th mat-header-cell *matHeaderCellDef mat-sort-header="EndDate">Ends</th>
              <td mat-cell *matCellDef="let policy">{{ policy.endDate | date }}</td>
            </ng-container>
            <tr mat-header-row *matHeaderRowDef="columns()"></tr>
            <tr mat-row *matRowDef="let row; columns: columns()"></tr>
          </table>
        </div>
        <mat-paginator
          aria-label="Pages of policies"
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
export class PolicyListPage {
  protected readonly describe = describeError;
  protected readonly pageSize = 20;
  protected readonly pageNumber = signal(1);
  protected readonly status = signal<PolicyStatus | null>(null);
  protected readonly search = new FormControl('', { nonNullable: true });
  private readonly order = signal<{ sort: PolicySort; descending: boolean }>({ sort: 'CreatedAt', descending: true });
  private readonly searchText = toSignal(
    this.search.valueChanges.pipe(
      debounceTime(300),
      distinctUntilChanged(),
      tap(() => this.pageNumber.set(1)),
    ),
    { initialValue: '' },
  );
  private readonly user = inject(AuthService).user;

  protected readonly isAgent = computed(() => this.user()?.role === 'Agent');
  protected readonly isFiltered = computed(() => this.status() !== null || this.searchText() !== '');
  protected readonly statuses = computed(() =>
    this.isAgent() ? POLICY_STATUSES : POLICY_STATUSES.filter((status) => status !== 'Draft'),
  );
  protected readonly columns = computed(() =>
    this.isAgent()
      ? ['number', 'customer', 'type', 'status', 'premium', 'ends']
      : ['number', 'type', 'status', 'premium', 'ends'],
  );
  protected readonly policies = httpResource<PolicyPage>(() => {
    const status = this.status();
    return {
      url: '/api/v1/policies',
      params: {
        ...this.order(),
        ...(status ? { status } : {}),
        search: this.searchText(),
        page: this.pageNumber(),
        pageSize: this.pageSize,
      },
    };
  });
  protected readonly latest = latestValue(this.policies);

  protected filterBy(status: PolicyStatus | null): void {
    this.status.set(status);
    this.pageNumber.set(1);
  }

  protected sortBy(sort: Sort): void {
    this.order.set(
      sort.direction
        ? { sort: sort.active as PolicySort, descending: sort.direction === 'desc' }
        : { sort: 'CreatedAt', descending: true },
    );
    this.pageNumber.set(1);
  }
}
