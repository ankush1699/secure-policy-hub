import { Clipboard } from '@angular/cdk/clipboard';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Observable } from 'rxjs';
import { describeError } from '../../core/api/errors';
import { MfaSetup } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { CodeForm } from '../../shared/code-form';
import { QrCode } from '../../shared/qr-code';

@Component({
  selector: 'app-security-page',
  imports: [
    CodeForm,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    QrCode,
    ReactiveFormsModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h1>Sign-in security</h1>
    <p class="muted">
      With two-step sign-in, someone who knows your password still cannot get in without your phone.
      @if (admin) {
        Administrators must use it.
      }
    </p>
    <p class="notice" aria-live="polite">{{ notice() }}</p>

    <mat-card appearance="outlined">
      @if (recoveryCodes(); as codes) {
        <h2>Save your recovery codes</h2>
        <p>
          If you lose your phone, each of these codes lets you sign in once. They are shown only now. Keep them in a
          password manager or on paper.
        </p>
        <ul class="codes">
          @for (code of codes; track code) {
            <li>
              <code>{{ code }}</code>
            </li>
          }
        </ul>
        <div class="actions">
          <button matButton="outlined" type="button" (click)="copy(codes)">Copy all</button>
          <button matButton="filled" type="button" (click)="done()">I have saved them</button>
        </div>
      } @else if (setup(); as current) {
        <h2>Connect your authenticator app</h2>
        <p>Scan this code with an app such as Google Authenticator, Microsoft Authenticator or 1Password.</p>
        <app-qr-code [text]="current.uri" label="QR code for your authenticator app" />
        <p>
          Cannot scan it? Type this key into the app: <code class="secret">{{ current.secret }}</code>
        </p>
        <p>Then enter the six digits that the app shows.</p>
        <app-code-form action="Turn on" [busy]="busy()" [error]="error()" (entered)="enable($event)" />
      } @else if (mfaEnabled()) {
        <h2>Two-step sign-in is on</h2>
        @if (action(); as chosen) {
          <p>{{ chosen === 'replace' ? 'The old recovery codes stop working.' : 'Your password alone will be enough again.' }}
            Enter a code to continue.</p>
          <app-code-form
            [action]="chosen === 'replace' ? 'Create new codes' : 'Turn off'"
            [busy]="busy()"
            [error]="error()"
            (entered)="chosen === 'replace' ? replace($event) : disable($event)"
          />
          <button matButton type="button" (click)="choose(null)">Cancel</button>
        } @else {
          <p>You are asked for a code from your authenticator app at each sign-in.</p>
          <div class="actions">
            <button matButton="outlined" type="button" (click)="choose('replace')">Create new recovery codes</button>
            @if (!admin) {
              <button matButton="outlined" type="button" (click)="choose('disable')">Turn off</button>
            }
          </div>
        }
      } @else {
        <h2>Two-step sign-in is off</h2>
        <p>Enter your password to set it up. You are signed out on all other devices when it is on.</p>
        <form (submit)="begin($event)">
          <mat-form-field appearance="outline">
            <mat-label>Password</mat-label>
            <input matInput type="password" [formControl]="password" autocomplete="current-password" />
            <mat-error>Enter your password.</mat-error>
          </mat-form-field>
          @if (error()) {
            <p class="error" role="alert">{{ error() }}</p>
          }
          <button matButton="filled" type="submit" [disabled]="busy()">Set up</button>
        </form>
      }
    </mat-card>
  `,
  styles: `
    mat-card {
      max-width: 36rem;
      padding: 1.5rem;
    }
    form {
      display: grid;
      gap: 0.75rem;
      max-width: 24rem;
    }
    .codes {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(12rem, 1fr));
      gap: 0.5rem;
      padding: 0;
      margin: 0 0 1.5rem;
      list-style: none;
    }
    .secret {
      overflow-wrap: anywhere;
    }
    mat-card > button {
      align-self: flex-start;
      margin-top: 0.5rem;
    }
    .actions {
      display: flex;
      flex-wrap: wrap;
      gap: 0.5rem;
    }
  `,
})
export class SecurityPage {
  private readonly auth = inject(AuthService);
  private readonly clipboard = inject(Clipboard);
  protected readonly admin = this.auth.user()?.role === 'Admin';
  protected readonly mfaEnabled = this.auth.mfaEnabled;
  protected readonly password = new FormControl('', { nonNullable: true, validators: Validators.required });
  protected readonly setup = signal<MfaSetup | null>(null);
  protected readonly recoveryCodes = signal<string[] | null>(null);
  protected readonly action = signal<'replace' | 'disable' | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly notice = signal('');

  protected begin(event: Event): void {
    event.preventDefault();
    this.password.markAsTouched();
    if (this.password.valid) {
      const password = this.password.value;
      this.password.reset();
      this.run(this.auth.beginMfaSetup(password), (setup) => this.setup.set(setup));
    }
  }

  protected enable(code: string): void {
    this.run(this.auth.enableMfa(code), (codes) => {
      this.setup.set(null);
      this.recoveryCodes.set(codes);
    });
  }

  protected replace(code: string): void {
    this.run(this.auth.replaceRecoveryCodes(code), (codes) => {
      this.action.set(null);
      this.recoveryCodes.set(codes);
    });
  }

  protected disable(code: string): void {
    this.run(this.auth.disableMfa(code), () => {
      this.action.set(null);
      this.notice.set('Two-step sign-in is off.');
    });
  }

  protected choose(action: 'replace' | 'disable' | null): void {
    this.error.set('');
    this.notice.set('');
    this.action.set(action);
  }

  protected copy(codes: string[]): void {
    this.notice.set(
      this.clipboard.copy(codes.join('\n')) ? 'Copied.' : 'Copying did not work. Write the codes down instead.',
    );
  }

  protected done(): void {
    this.recoveryCodes.set(null);
    this.notice.set('');
  }

  private run<T>(request: Observable<T>, next: (value: T) => void): void {
    if (this.busy()) {
      return;
    }
    this.busy.set(true);
    this.error.set('');
    this.notice.set('');
    request.subscribe({
      next: (value) => {
        this.busy.set(false);
        next(value);
      },
      error: (error: unknown) => {
        this.busy.set(false);
        this.error.set(describeError(error));
      },
    });
  }
}
