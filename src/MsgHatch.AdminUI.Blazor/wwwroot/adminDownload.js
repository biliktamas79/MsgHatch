// Saves a stream of the server as a file of the browser (D617): a blob of the stream, and a click on a link with the download name.
export async function download(fileName, contentStreamReference) {
    const blob = new Blob([await contentStreamReference.arrayBuffer()]);
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = fileName ?? '';
    link.click();
    link.remove();
    URL.revokeObjectURL(url);
}
