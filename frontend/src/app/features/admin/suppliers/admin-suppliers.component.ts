import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { SupplierDto } from '../../../core/models/drug.model';
import { SupplierService } from '../../../core/services/supplier.service';
import { ToastService } from '../../../core/services/toast.service';
import { extractApiError } from '../../../core/utils/error.util';

@Component({
  selector: 'app-admin-suppliers',
  standalone: true,
  imports: [ReactiveFormsModule],
  templateUrl: './admin-suppliers.component.html',
})
export class AdminSuppliersComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly supplierService = inject(SupplierService);
  private readonly toast = inject(ToastService);

  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly modalOpen = signal(false);
  readonly formError = signal<string | null>(null);
  readonly editingSupplier = signal<SupplierDto | null>(null);
  readonly suppliers = signal<SupplierDto[]>([]);

  readonly form = this.fb.nonNullable.group({
    supplierName: ['', [Validators.required, Validators.minLength(2), Validators.maxLength(150)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(150)]],
    phoneNumber: ['', [Validators.required, Validators.pattern(/^[6-9]\d{9}$/)]],
    address: ['', [Validators.required, Validators.minLength(5), Validators.maxLength(300)]],
  });

  ngOnInit(): void {
    this.loadSuppliers();
  }

  loadSuppliers(): void {
    this.loading.set(true);
    this.supplierService.getAll().subscribe({
      next: (list) => {
        this.suppliers.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.error(extractApiError(err, 'Failed to load suppliers.'));
      },
    });
  }

  openCreate(): void {
    this.editingSupplier.set(null);
    this.formError.set(null);
    this.form.reset({ supplierName: '', email: '', phoneNumber: '', address: '' });
    this.modalOpen.set(true);
  }

  openEdit(s: SupplierDto): void {
    this.editingSupplier.set(s);
    this.formError.set(null);
    this.form.patchValue({
      supplierName: s.supplierName,
      email: s.email,
      phoneNumber: s.phoneNumber,
      address: s.address,
    });
    this.modalOpen.set(true);
  }

  saveSupplier(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      this.formError.set('Please fill all fields with valid values.');
      return;
    }
    this.saving.set(true);
    this.formError.set(null);
    const payload = this.form.getRawValue();
    const editing = this.editingSupplier();

    const req$ = editing
      ? this.supplierService.update(editing.supplierId, payload)
      : this.supplierService.create(payload);

    req$.subscribe({
      next: () => {
        this.saving.set(false);
        this.modalOpen.set(false);
        this.toast.success(editing ? 'Supplier updated.' : 'Supplier added.');
        this.loadSuppliers();
      },
      error: (err) => {
        this.saving.set(false);
        this.formError.set(extractApiError(err, 'Failed to save supplier.'));
      },
    });
  }

  deleteSupplier(s: SupplierDto): void {
    if (!confirm(`Delete supplier "${s.supplierName}"?`)) return;
    this.supplierService.delete(s.supplierId).subscribe({
      next: () => {
        this.toast.success('Supplier deleted.');
        this.loadSuppliers();
      },
      error: (err) => this.toast.error(extractApiError(err, 'Could not delete supplier.')),
    });
  }
}
