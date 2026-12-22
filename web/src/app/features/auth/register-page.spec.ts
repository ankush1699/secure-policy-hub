import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { RegisterPage } from './register-page';

describe('RegisterPage', () => {
  it('shows a message from the API next to the field it belongs to', async () => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(RegisterPage);
    await fixture.whenStable();
    const page = fixture.nativeElement as HTMLElement;
    const values = ['Ann', 'ann@example.test', 'correct horse battery staple'];
    page.querySelectorAll('input').forEach((input, index) => {
      input.value = values[index] ?? '';
      input.dispatchEvent(new Event('input'));
    });

    page.querySelector('form')?.dispatchEvent(new Event('submit'));
    TestBed.inject(HttpTestingController)
      .expectOne('/api/v1/auth/register')
      .flush({ errors: { email: ['This email address cannot be used.'] } }, { status: 400, statusText: 'Bad Request' });
    await fixture.whenStable();

    expect(page.querySelectorAll('mat-form-field')[1]?.textContent).toContain('This email address cannot be used.');
  });
});
