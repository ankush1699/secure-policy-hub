import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { describeError } from '../core/api/errors';
import { AuthService } from '../core/auth/auth.service';
import { CodeForm } from './code-form';

/** Asks for a code before an important action. Closes with true once the server has accepted it. */
@Component({
  selector: 'app-confirm-dialog',
  imports: [CodeForm, MatButtonModule, MatDialogModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title>Confirm it is you</h2>
    <mat-dialog-content>
      <p>{{ question }} Your last code was entered more than 15 minutes ago. Enter a new one.</p>
      <app-code-form action="Confirm" [busy]="busy()" [error]="error()" (entered)="confirm($event)" />
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button matButton type="button" mat-dialog-close>Cancel</button>
    </mat-dialog-actions>
  `,
})
export class ConfirmDialog {
  protected readonly question = inject<string>(MAT_DIALOG_DATA);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  private readonly auth = inject(AuthService);
  private readonly dialog = inject<MatDialogRef<ConfirmDialog, boolean>>(MatDialogRef);

  protected confirm(code: string): void {
    this.busy.set(true);
    this.error.set('');
    this.auth.confirmMfa(code).subscribe({
      next: (confirmed) => this.dialog.close(confirmed),
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(describeError(error));
      },
    });
  }
}
