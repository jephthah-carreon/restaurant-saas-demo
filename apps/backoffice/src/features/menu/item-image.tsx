import { DishImage } from '@demo/ui/dish-image';
import { Field } from '@demo/ui/field';
import { useState, type ChangeEvent } from 'react';
import { useController, type UseFormReturn } from 'react-hook-form';
import { backoffice } from '../../shared/api';
import type { useWrite } from '../../shared/use-write';
import { shownImage, type ItemOutput, type ItemValues } from './item-schema';
import type { Menu } from './menu-query';

const uploadedPhoto = 'uploaded-photo';
const maxBytes = 5 * 1024 * 1024;

/** The item's picture: none, a preset image, or a photo of its own. A shared demo restaurant can't upload one. */
export function ItemImage({
  form,
  menu,
  upload,
}: {
  form: UseFormReturn<ItemValues, unknown, ItemOutput>;
  menu: Menu;
  upload: ReturnType<typeof useWrite>;
}) {
  const {
    field: { ref, name, onBlur, onChange, value: image },
    fieldState,
  } = useController({ control: form.control, name: 'image' });
  // Kept while something else is chosen, so the person can go back to it.
  const [putAside, setPutAside] = useState(image);
  const photo = [image, putAside].find((candidate) => candidate?.id);
  const [uploadedId, setUploadedId] = useState<string | null>(null);

  function choose(key: string) {
    if (image?.id) {
      setPutAside(image);
    }

    const preset = menu.presetImages.find((candidate) => candidate.key === key);
    onChange(
      key === uploadedPhoto
        ? photo
        : preset
          ? { id: null, presetKey: preset.key, url: preset.url }
          : null,
    );
  }

  async function send(event: ChangeEvent<HTMLInputElement>) {
    const input = event.target;
    const file = input.files?.[0];
    if (!file || upload.busy) {
      return;
    }

    if (file.size > maxBytes) {
      upload.setMessage('Choose a photo of up to 5 MB.');
    } else {
      const result = await upload.run(
        () =>
          backoffice.POST('/api/backoffice/menu/images', {
            // The API document can only call the file a string.
            body: file as unknown as string,
            bodySerializer: (body) => body,
            headers: { 'Content-Type': 'application/octet-stream' },
          }),
        "Couldn't upload the photo. Try again.",
      );
      if (result?.data) {
        const photo = shownImage(result.data);
        onChange(photo);
        setPutAside(photo);
        setUploadedId(result.data.id);
        form.clearErrors('image');
      }
    }

    // Lets the same file be chosen again.
    input.value = '';
  }

  return (
    <div className="flex flex-wrap items-start gap-4">
      <DishImage url={image?.url} className="w-32" />
      <div className="flex min-w-48 flex-1 flex-col gap-4">
        <Field.Root error={fieldState.error?.message}>
          <Field.Label>Image</Field.Label>
          <Field.Select
            ref={ref}
            name={name}
            onBlur={onBlur}
            disabled={upload.busy}
            value={image?.id ? uploadedPhoto : (image?.presetKey ?? '')}
            onChange={(event) => choose(event.target.value)}
          >
            <option value="">No image</option>
            {photo ? <option value={uploadedPhoto}>Uploaded photo</option> : null}
            {menu.presetImages.map(({ key, name: label }) => (
              <option key={key} value={key}>
                {label}
              </option>
            ))}
          </Field.Select>
          <Field.Error />
        </Field.Root>
        {!menu.canUploadPhotos ? null : (
          <Field.Root error={upload.message}>
            <Field.Label>Upload a photo</Field.Label>
            <Field.Control
              type="file"
              accept="image/jpeg,image/png,image/webp"
              className="py-2"
              // Not disabled, which would drop the focus.
              aria-disabled={upload.busy}
              onClick={(event) => {
                if (upload.busy) {
                  event.preventDefault();
                }
              }}
              onChange={(event) => void send(event)}
            />
            <Field.Hint>JPEG, PNG or WebP, up to 5 MB.</Field.Hint>
            <div role="alert">
              <Field.Error />
            </div>
          </Field.Root>
        )}
        <p role="status" className="text-sm">
          {upload.busy
            ? 'Uploading…'
            : uploadedId !== null && image?.id === uploadedId
              ? 'Photo uploaded. Save the item to use it.'
              : null}
        </p>
      </div>
    </div>
  );
}
