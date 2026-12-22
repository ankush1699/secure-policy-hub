import { HttpClient, httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { describeError, needsMfa } from '../../core/api/errors';
import { ROLES, User, UserPage } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { ConfirmDialog } from '../../shared/confirm-dialog';
import { latestValue } from '../../shared/latest-value';

@Component({
  selector: 'app-users-page',
  imports: [MatFormFieldModule, MatPaginatorModule, MatProgressBarModule, MatSelectModule, MatTableModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Users</h1>
    <p class="muted">A changed role takes effect at the next sign-in. The user is signed out everywhere.</p>
    <p class="notice" aria-live="polite">{{ notice() }}</p>
    <div class="progress">
      @if (users.isLoading()) {
        <mat-progress-bar mode="indeterminate" aria-label="Loading users" />
      }
    </div>
    @if (users.error()) {
      <p class="error" role="alert">{{ describe(users.error()) }}</p>
    } @else if (latest(); as current) {
      <div class="table">
        <table mat-table [dataSource]="current.items">
          <ng-container matColumnDef="name">
            <th mat-header-cell *matHeaderCellDef>Name</th>
            <td mat-cell *matCellDef="let user">{{ user.fullName }}</td>
          </ng-container>
          <ng-container matColumnDef="email">
            <th mat-header-cell *matHeaderCellDef>Email</th>
            <td mat-cell *matCellDef="let user">{{ user.email }}</td>
          </ng-container>
          <ng-container matColumnDef="role">
            <th mat-header-cell *matHeaderCellDef>Role</th>
            <td mat-cell *matCellDef="let user">
              @if (user.id === self()?.id) {
                {{ user.role }} (you)
              } @else {
                <mat-form-field appearance="outline" subscriptSizing="dynamic">
                  <mat-select
                    [aria-label]="'Role of ' + user.fullName"
                    [value]="user.role"
                    (selectionChange)="changeRole(user, $event.value)"
                  >
                    @for (role of roles; track role) {
                      <mat-option [value]="role">{{ role }}</mat-option>
                    }
                  </mat-select>
                </mat-form-field>
              }
            </td>
          </ng-container>
          <tr mat-header-row *matHeaderRowDef="columns"></tr>
          <tr mat-row *matRowDef="let row; columns: columns"></tr>
        </table>
      </div>
      <mat-paginator
        aria-label="Pages of users"
        [length]="current.totalCount"
        [pageIndex]="page() - 1"
        [pageSize]="pageSize"
        [hidePageSize]="true"
        (page)="show($event)"
      />
    }
  `,
})
export class UsersPage {
  protected readonly describe = describeError;
  protected readonly roles = ROLES;
  protected readonly columns = ['name', 'email', 'role'];
  protected readonly pageSize = 20;
  protected readonly page = signal(1);
  protected readonly notice = signal('');
  protected readonly self = inject(AuthService).user;
  protected readonly users = httpResource<UserPage>(() => ({
    url: '/api/v1/admin/users',
    params: { page: this.page(), pageSize: this.pageSize },
  }));
  protected readonly latest = latestValue(this.users);
  private readonly http = inject(HttpClient);
  private readonly dialog = inject(MatDialog);

  protected show(event: PageEvent): void {
    this.page.set(event.pageIndex + 1);
  }

  protected changeRole(user: User, role: string): void {
    this.http.put(`/api/v1/admin/users/${user.id}/role`, { role }).subscribe({
      next: () => {
        this.notice.set(`${user.fullName} now has the role ${role}.`);
        this.users.reload();
      },
      error: (error: unknown) => {
        if (needsMfa(error)) {
          this.confirmFirst(user, role);
          return;
        }
        this.notice.set(describeError(error));
        this.users.reload();
      },
    });
  }

  private confirmFirst(user: User, role: string): void {
    this.dialog
      .open<ConfirmDialog, string, boolean>(ConfirmDialog, { data: `Give ${user.fullName} the role ${role}?` })
      .afterClosed()
      .subscribe((confirmed) => {
        if (confirmed) {
          this.changeRole(user, role);
        } else {
          this.notice.set('Nothing was changed.');
          this.users.reload();
        }
      });
  }
}
