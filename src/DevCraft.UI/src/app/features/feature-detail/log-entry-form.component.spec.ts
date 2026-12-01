import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { LogEntryFormComponent } from './log-entry-form.component';
import { ImageUploadModalComponent } from '../../shared/image-upload-modal.component';
import { ApiService } from '../../core/api.service';

describe('LogEntryForm', () => {
  it('appends image markdown', async () => {
    const api = {
      uploadImage: vi.fn().mockResolvedValue({ path: 'images/f1/shot.png', markdown: '![shot](images/f1/shot.png)' }),
      addLog: vi.fn().mockResolvedValue({ ok: true }),
    };
    await TestBed.configureTestingModule({
      imports: [LogEntryFormComponent],
      providers: [{ provide: ApiService, useValue: api }],
    }).compileComponents();

    const fixture = TestBed.createComponent(LogEntryFormComponent);
    fixture.componentRef.setInput('featureId', 'f1');
    fixture.detectChanges();
    await fixture.whenStable();

    const element = fixture.nativeElement as HTMLElement;
    const textarea = element.querySelector('textarea') as HTMLTextAreaElement;
    textarea.value = 'The login button is misaligned.';
    textarea.dispatchEvent(new Event('input'));
    fixture.detectChanges();

    const addImage = Array.from(element.querySelectorAll('button')).find((b) => b.textContent?.trim() === 'Add Image');
    expect(addImage).toBeTruthy();
    addImage!.click();
    fixture.detectChanges();
    await fixture.whenStable();

    const modal = fixture.debugElement.query(By.directive(ImageUploadModalComponent));
    expect(modal).toBeTruthy();
    const file = new File([new Uint8Array([137, 80, 78, 71])], 'shot.png', { type: 'image/png' });
    await (modal.componentInstance as ImageUploadModalComponent).upload(file);
    fixture.detectChanges();
    await fixture.whenStable();

    expect(api.uploadImage).toHaveBeenCalledWith('f1', file);
    expect(fixture.componentInstance.text()).toBe('The login button is misaligned.\n\n![shot](images/f1/shot.png)');
    expect((element.querySelector('textarea') as HTMLTextAreaElement).value).toBe(
      'The login button is misaligned.\n\n![shot](images/f1/shot.png)',
    );
    expect(fixture.debugElement.query(By.directive(ImageUploadModalComponent))).toBeNull();
  });
});
